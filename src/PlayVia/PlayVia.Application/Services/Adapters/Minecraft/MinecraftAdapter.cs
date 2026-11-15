using System.Text.Json;
using System.Text.RegularExpressions;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Validations;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services.Adapters.Minecraft;

// The main Minecraft: Java Edition adapter. It verifies a version's declared
// distribution and game version against its Compose service (for the
// itzg/minecraft-server image: TYPE, VERSION, ENABLE_RCON, LEVEL, UID, GID),
// derives the trusted folder layout, and delegates each capability to its
// own feature implementation. Console features use RCON through the image's
// rcon-cli inside the container: the RCON password is generated and kept by
// the image in the container and never passes through PlayVia.
public sealed partial class MinecraftAdapter
    : IGameRuntimeAdapter, IGameContentAdapter, IGameAdministrationAdapter, IGameFileAdapter, IGameSettingsAdapter
{
    public const string ItzgDataDirectory = "/data";
    public const string ServerPropertiesFile = "server.properties";
    public const string LevelNameProperty = "level-name";

    // The server list shows two lines; Server List Ping reports at most 256 characters.
    public const int MaxMotdLength = 150;
    public const int MaxMotdLines = 2;

    // Mod files are Java archives; a world folder is recognized by its level.dat.
    public const string ModFileExtension = ".jar";
    public const string WorldMarkerFile = "level.dat";

    // Player names: 3-16 letters, digits or '_' (shorter legacy names exist, so 1-16 is accepted).
    public const int MaxPlayerNameLength = 16;

    // Chat and kick messages; Minecraft limits a command line to 256 characters.
    public const int MaxMessageLength = 200;

    [GeneratedRegex(@"^(?:docker\.io/)?itzg/minecraft-server(?::[A-Za-z0-9_][A-Za-z0-9_.-]{0,127})?(?:@sha256:[0-9a-f]{64})?$", RegexOptions.CultureInvariant)]
    private static partial Regex ItzgImagePattern();

    [GeneratedRegex("^[0-9]{1,9}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    private static readonly Dictionary<string, MinecraftDistribution> Distributions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["vanilla"] = MinecraftDistribution.Vanilla,
        ["paper"] = MinecraftDistribution.Paper,
        ["purpur"] = MinecraftDistribution.Purpur,
        ["fabric"] = MinecraftDistribution.Fabric,
        ["quilt"] = MinecraftDistribution.Quilt,
        ["forge"] = MinecraftDistribution.Forge,
        ["neoforge"] = MinecraftDistribution.NeoForge
    };

    private readonly MinecraftPlayerListFeature playerList = new();
    private readonly IReadOnlyDictionary<string, IMinecraftFeature> features;
    private readonly IReadOnlyList<IMinecraftMetricFeature> metrics;
    private readonly TimeProvider timeProvider;

    public MinecraftAdapter(TimeProvider timeProvider)
    {
        this.timeProvider = timeProvider;
        var playerCount = new MinecraftPlayerCountFeature();
        metrics =
        [
            new MinecraftTpsFeature(), new MinecraftMsptFeature(), new MinecraftLoadedEntitiesFeature(),
            new MinecraftLoadedChunksFeature()
        ];
        IMinecraftFeature[] all =
        [
            playerCount, playerList, .. metrics, new MinecraftMotdFeature(),
            new MinecraftPlayerHistoryFeature(playerCount), new MinecraftGracefulShutdownFeature(),
            new MinecraftGameCommandsFeature(), new MinecraftPlayerKickFeature(), new MinecraftWhitelistFeature(),
            new MinecraftServerLogsFeature(), new MinecraftPlayerMessagesFeature(), new MinecraftOperatorsFeature(),
            new MinecraftManagedConfigurationFeature(), new MinecraftModManagementFeature(),
            new MinecraftWorldManagementFeature()
        ];
        features = all.ToDictionary(feature => feature.Key, StringComparer.Ordinal);
    }

    public string Key => MinecraftCatalog.Key;

    public IReadOnlyCollection<string> ImplementedFeatures => features.Keys.ToArray();

    public IMinecraftFeature? FindFeature(string key) => features.GetValueOrDefault(key);

    public AdapterValidationResult Validate(AdapterValidationContext context)
    {
        var issues = new List<UploadIssue>();
        var runtime = BuildRuntime(context, issues);
        if (runtime is null || issues.Count > 0)
        {
            return new AdapterValidationResult(null, [], issues);
        }

        var evaluations = context.Configuration.Features
            .Select(key => features.TryGetValue(key, out var feature)
                ? feature.Evaluate(runtime)
                : new FeatureEvaluation(key, FeatureVerification.Unsupported, "The Minecraft adapter does not implement this feature."))
            .ToArray();
        return new AdapterValidationResult(runtime.Serialize(), evaluations, []);
    }

    public string? GetService(string normalizedConfigurationJson) =>
        MinecraftRuntime.Load(normalizedConfigurationJson)?.Service;

    public string? GetDeclaredGameVersion(string normalizedConfigurationJson) =>
        MinecraftRuntime.Load(normalizedConfigurationJson)?.GameVersion;

    // Evaluates every implemented feature, for tests and diagnostics.
    public IReadOnlyList<FeatureEvaluation> EvaluateAll(MinecraftRuntime runtime) =>
        features.Values.Select(feature => feature.Evaluate(runtime)).ToArray();

    public MinecraftRuntime? BuildRuntime(AdapterValidationContext context, List<UploadIssue> issues)
    {
        var configuration = context.Configuration;
        if (configuration.Runtime.ValueKind != JsonValueKind.Object)
        {
            issues.Add(Issue("The Minecraft adapter requires a runtime object with distribution and gameVersion.", "adapter.runtime"));
            return null;
        }

        string? distributionText = null;
        string? gameVersion = null;
        foreach (var property in configuration.Runtime.EnumerateObject())
        {
            switch (property.Name)
            {
                case "distribution" when property.Value.ValueKind == JsonValueKind.String:
                    distributionText = property.Value.GetString();
                    break;
                case "gameVersion" when property.Value.ValueKind == JsonValueKind.String:
                    gameVersion = property.Value.GetString();
                    break;
                default:
                    issues.Add(Issue($"The runtime property '{Shorten(property.Name)}' is not supported or has the wrong type.", $"adapter.runtime.{Shorten(property.Name)}"));
                    break;
            }
        }

        if (distributionText is null || !Distributions.TryGetValue(distributionText, out var distribution))
        {
            issues.Add(Issue(
                $"runtime.distribution must be one of: {string.Join(", ", Distributions.Keys)}.",
                "adapter.runtime.distribution"));
            return null;
        }

        if (!MinecraftVersion.IsValidLabel(gameVersion))
        {
            issues.Add(Issue(
                "runtime.gameVersion must be \"latest\" or a release such as \"1.21.1\". Snapshots cannot be verified.",
                "adapter.runtime.gameVersion"));
            return null;
        }

        gameVersion = gameVersion!.Equals(MinecraftVersion.Latest, StringComparison.OrdinalIgnoreCase)
            ? MinecraftVersion.Latest
            : gameVersion;

        var service = context.Service;
        var image = service.Image;
        var isItzg = image is not null && ItzgImagePattern().IsMatch(image);
        var hasSlp = context.Monitoring?.Game is { Type: "minecraft-slp" } monitor &&
            monitor.Service == configuration.Service;

        if (!isItzg)
        {
            return new MinecraftRuntime(
                configuration.Service, configuration.Features, distribution, gameVersion, image, false, null, hasSlp, null,
                "PlayVia can only verify the distribution, version and folder layout of the itzg/minecraft-server image.");
        }

        var environment = service.Environment;
        string? unverified = null;

        // TYPE and VERSION select what the image installs; they must match the declaration.
        var type = environment.GetValueOrDefault("TYPE", "VANILLA");
        if (IsConfigurable(type))
        {
            unverified = "TYPE is configurable per server, so the distribution cannot be verified.";
        }
        else if (!Distributions.TryGetValue(type, out var actual) || actual != distribution)
        {
            issues.Add(Issue(
                $"The declared distribution '{distributionText}' does not match the service's TYPE '{Shorten(type)}'.",
                "adapter.runtime.distribution"));
        }

        var version = environment.GetValueOrDefault("VERSION", "LATEST");
        if (IsConfigurable(version))
        {
            unverified ??= "VERSION is configurable per server, so the Minecraft version cannot be verified.";
        }
        else if (!string.Equals(version, gameVersion, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(Issue(
                $"The declared gameVersion '{gameVersion}' does not match the service's VERSION '{Shorten(version)}'.",
                "adapter.runtime.gameVersion"));
        }

        var rcon = environment.GetValueOrDefault("ENABLE_RCON", "true");
        var console = string.Equals(rcon, "true", StringComparison.OrdinalIgnoreCase)
            ? MinecraftRuntime.RconCliConsole
            : null;

        // The layout is known only when every value that shapes it is fixed.
        var level = environment.GetValueOrDefault("LEVEL", "world");
        var uid = environment.GetValueOrDefault("UID", "1000");
        var gid = environment.GetValueOrDefault("GID", "1000");
        var layout = Domain.Validations.ServerContentNamePolicy.IsValidWorldName(level) &&
                     IdPattern().IsMatch(uid) && IdPattern().IsMatch(gid)
            ? new MinecraftLayout(
                ItzgDataDirectory,
                ItzgDataDirectory + "/mods",
                ItzgDataDirectory + "/unloaded_mods",
                level,
                ItzgDataDirectory + "/playvia_worlds",
                $"{uid}:{gid}")
            : null;

        // The image writes MOTD and level-name (from LEVEL) to server.properties
        // on every start only when the environment sets them; otherwise the
        // file keeps its value.
        MinecraftPropertySource PropertySource(string variable) =>
            environment.TryGetValue(variable, out var value)
                ? IsConfigurable(value) ? MinecraftPropertySource.Configurable : MinecraftPropertySource.Environment
                : environment.ContainsKey("CUSTOM_SERVER_PROPERTIES") || environment.ContainsKey("SERVER_PROPERTIES")
                    ? MinecraftPropertySource.Custom
                    : MinecraftPropertySource.File;

        return new MinecraftRuntime(
            configuration.Service, configuration.Features, distribution, gameVersion, image, true, console, hasSlp,
            layout, unverified, PropertySource("MOTD"), PropertySource("LEVEL"));
    }

    public async Task<IReadOnlyList<MetricReading>> ReadMetricsAsync(
        string normalizedConfigurationJson,
        IReadOnlySet<string> verifiedFeatures,
        IGameConsole console,
        CancellationToken cancellationToken)
    {
        var session = new MinecraftConsoleSession(console, timeProvider);
        var readings = new List<MetricReading>();
        foreach (var metric in metrics)
        {
            readings.Add(verifiedFeatures.Contains(metric.Key)
                ? await metric.ReadAsync(session, cancellationToken)
                : new MetricReading(metric.Key, MetricState.Unsupported, null,
                    "This server definition version does not declare a verified source for this metric.", null));
        }

        return readings;
    }

    public Task<PlayerListReading> ReadPlayersAsync(
        string normalizedConfigurationJson,
        IGameConsole console,
        CancellationToken cancellationToken) =>
        playerList.ReadAsync(new MinecraftConsoleSession(console, timeProvider), cancellationToken);

    public ConsoleCommandPlan PlanCommand(string normalizedConfigurationJson, string command)
    {
        var validation = GameCommandPolicy.Validate(command);
        return validation.Command is { } normalized
            ? new ConsoleCommandPlan(MinecraftRuntime.ConsoleArguments(normalized), null, null)
            : new ConsoleCommandPlan(null, validation.Code, validation.Message);
    }

    public IReadOnlyList<string>? BroadcastCommand(string normalizedConfigurationJson, string message) =>
        MinecraftRuntime.Load(normalizedConfigurationJson) is { HasConsole: true } &&
        message.Trim().Length > 0 && RejectText(message.Trim(), "message_invalid") is null
            ? MinecraftRuntime.ConsoleArguments("say " + message.Trim())
            : null;

    // rcon-cli reports connection problems on standard error ("Failed to
    // connect to RCON server" followed by the cause); verified against the
    // itzg image with a wrong password and a closed port.
    public string? DescribeConsoleFailure(ContainerCommandResult result)
    {
        var error = result.ErrorOutput;
        if (error.Contains("authentication failed", StringComparison.OrdinalIgnoreCase))
        {
            return "The server's RCON rejected the console password (authentication failed). Console features " +
                   MinecraftRequirements.RconRequirement + "; restart the server so the image sets its password again.";
        }

        if (error.Contains("connection refused", StringComparison.OrdinalIgnoreCase))
        {
            return "The server's RCON is not accepting connections: it is disabled (enable-rcon in server.properties) or " +
                   "the server is still starting. Console features " + MinecraftRequirements.RconRequirement + ".";
        }

        if (error.Contains("i/o timeout", StringComparison.OrdinalIgnoreCase) ||
            error.Contains("deadline exceeded", StringComparison.OrdinalIgnoreCase))
        {
            return "The server's RCON did not answer in time.";
        }

        if (result.ExitCode is 126 or 127 || error.Contains("executable file not found", StringComparison.OrdinalIgnoreCase))
        {
            return "This container has no rcon-cli, so the RCON console is not available.";
        }

        return null;
    }

    public ConsoleCommandPlan PlanKick(string normalizedConfigurationJson, string player, string? message)
    {
        if (RejectPlayer(player) is { } rejected)
        {
            return rejected;
        }

        var reason = message?.Trim() ?? string.Empty;
        return reason.Length == 0
            ? Plan($"kick {player}")
            : RejectText(reason, "kick_message_invalid") ?? Plan($"kick {player} {reason}");
    }

    public ConsoleCommandPlan PlanMessage(string normalizedConfigurationJson, string? player, string message)
    {
        var text = message?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return Reject("message_required", "Enter a message.");
        }

        if (RejectText(text, "message_invalid") is { } rejected)
        {
            return rejected;
        }

        if (player is null)
        {
            return Plan($"say {text}");
        }

        return RejectPlayer(player) ?? Plan($"tell {player} {text}");
    }

    public ConsoleCommandPlan PlanWhitelist(string normalizedConfigurationJson, WhitelistAction action, string? player) =>
        action switch
        {
            WhitelistAction.Enable => Plan("whitelist on"),
            WhitelistAction.Disable => Plan("whitelist off"),
            WhitelistAction.Add => RejectPlayer(player) ?? Plan($"whitelist add {player}"),
            WhitelistAction.Remove => RejectPlayer(player) ?? Plan($"whitelist remove {player}"),
            _ => Reject("whitelist_action_invalid", "The whitelist action is invalid.")
        };

    public ConsoleCommandPlan PlanOperator(string normalizedConfigurationJson, OperatorAction action, string player) =>
        RejectPlayer(player) ?? action switch
        {
            OperatorAction.Grant => Plan($"op {player}"),
            OperatorAction.Revoke => Plan($"deop {player}"),
            _ => Reject("operator_action_invalid", "The operator action is invalid.")
        };

    public IReadOnlyList<string> WhitelistListArguments(string normalizedConfigurationJson) =>
        MinecraftRuntime.ConsoleArguments("whitelist list");

    public IReadOnlyList<string>? ParseWhitelist(string output) => MinecraftConsoleParser.ParseWhitelist(output);

    public IReadOnlyList<string>? OperatorListArguments(string normalizedConfigurationJson) =>
        MinecraftRuntime.Load(normalizedConfigurationJson) is { Layout: { } layout }
            ? ["cat", layout.DataDirectory + "/ops.json"]
            : null;

    public IReadOnlyList<GameOperator>? ParseOperators(string output) => MinecraftConsoleParser.ParseOperators(output);

    public GameActionOutcome InterpretOutcome(string output) => MinecraftConsoleParser.InterpretOutcome(output);

    private static ConsoleCommandPlan Plan(string command) => new(MinecraftRuntime.ConsoleArguments(command), null, null);

    private static ConsoleCommandPlan Reject(string code, string message) => new(null, code, message);

    private static ConsoleCommandPlan? RejectPlayer(string? player) =>
        MinecraftConsoleParser.IsValidPlayerName(player)
            ? null
            : Reject("player_invalid", "Player names have 1-16 letters, digits or underscores.");

    private static ConsoleCommandPlan? RejectText(string text, string code) =>
        text.Length > MaxMessageLength
            ? Reject(code, $"Messages may have at most {MaxMessageLength} characters.")
            : text.Any(char.IsControl) || text.Contains('§')
                ? Reject(code, "Messages must be a single line without control or formatting characters.")
                : null;

    // The image writes the RCON password (random unless the package sets one)
    // to rcon-cli's credential files and to server.properties.
    public IReadOnlyList<ProtectedServerFile> GetProtectedFiles(string normalizedConfigurationJson)
    {
        if (MinecraftRuntime.Load(normalizedConfigurationJson) is not { IsItzgImage: true, Layout: { } layout })
        {
            return [];
        }

        const string reason = "This file holds the server's RCON password.";
        return
        [
            new ProtectedServerFile($"{layout.DataDirectory}/.rcon-cli.env", ProtectedFileAccess.Hidden, [], reason),
            new ProtectedServerFile($"{layout.DataDirectory}/.rcon-cli.yaml", ProtectedFileAccess.Hidden, [], reason),
            new ProtectedServerFile(
                $"{layout.DataDirectory}/{ServerPropertiesFile}",
                ProtectedFileAccess.Redacted,
                ["rcon.password"],
                "server.properties holds the server's RCON password (rcon.password).")
        ];
    }

    // Every protected file of this adapter is a .properties file.
    public string Redact(ProtectedServerFile file, string content) => PropertiesFile.Redact(content, file.RedactedKeys);

    public string Restore(ProtectedServerFile file, string editedContent, string storedContent) =>
        PropertiesFile.Restore(editedContent, storedContent, file.RedactedKeys);

    public MotdSetting? GetMotdSetting(string normalizedConfigurationJson) =>
        MinecraftRuntime.Load(normalizedConfigurationJson) is { Layout: { } layout } runtime &&
        new MinecraftMotdFeature().Evaluate(runtime).Verification == FeatureVerification.Verified
            ? new MotdSetting(
                runtime.Service, layout.DataDirectory, ServerPropertiesFile, layout.FileOwner, true, MaxMotdLength, MaxMotdLines,
                "Minecraft reads the MOTD from server.properties when it starts and has no command that changes it while it runs. " +
                "PlayVia changes only the motd entry of that file; a running server is restarted with the restart option you choose.",
                "Minecraft formatting codes such as §a (colors 0-9 and a-f, styles k-o, reset r) are allowed.")
            : null;

    // Up to two lines; formatting codes (§ and one of 0-9, a-f, k-o, r) are
    // allowed, other control characters are not.
    public MotdValidation ValidateMotd(string? motd)
    {
        var lines = (motd ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Select(line => line.TrimEnd())
            .ToArray();
        var text = string.Join('\n', lines).Trim('\n');
        if (text.Trim().Length == 0)
        {
            return new MotdValidation(null, "motd_required", "Enter a message of the day.");
        }

        if (text.Length > MaxMotdLength)
        {
            return new MotdValidation(null, "motd_too_long", $"The MOTD may have at most {MaxMotdLength} characters.");
        }

        if (text.Count(character => character == '\n') > MaxMotdLines - 1)
        {
            return new MotdValidation(null, "motd_invalid", "The MOTD may have at most two lines.");
        }

        if (text.Any(character => char.IsControl(character) && character != '\n') ||
            MotdFormattingPattern().Replace(text, string.Empty).Contains('§'))
        {
            return new MotdValidation(null, "motd_invalid",
                "The MOTD may not contain control characters; '§' must be followed by a formatting code (0-9, a-f, k-o or r).");
        }

        return new MotdValidation(text, null, null);
    }

    public string? ReadMotd(string configurationFileContent) =>
        PropertiesFile.Read(configurationFileContent, "motd");

    public string WriteMotd(string configurationFileContent, string motd) =>
        PropertiesFile.Write(configurationFileContent, "motd", motd);

    public string DisplayText(string motd) => MotdFormattingPattern().Replace(motd, string.Empty).Trim();

    // Any section sign and the character after it: a formatting code.
    public string RemoveFormatting(string text) => FormattingCodePattern().Replace(text, string.Empty);

    [GeneratedRegex("§.", RegexOptions.CultureInvariant)]
    private static partial Regex FormattingCodePattern();

    public AdministrationRules GetAdministrationRules(string normalizedConfigurationJson) =>
        new(MaxPlayerNameLength, MaxMessageLength, $"Minecraft player names have 1-{MaxPlayerNameLength} letters, digits or '_'.");

    [GeneratedRegex("§[0-9a-fk-orA-FK-OR]", RegexOptions.CultureInvariant)]
    private static partial Regex MotdFormattingPattern();

    public ContentLayout? GetLayout(string normalizedConfigurationJson) =>
        MinecraftRuntime.Load(normalizedConfigurationJson) is { Layout: { } layout } runtime
            ? new ContentLayout(
                runtime.Service,
                layout.DataDirectory,
                MinecraftModManagementFeature.ModLoaders.Contains(runtime.Distribution) ? layout.ModsDirectory : null,
                MinecraftModManagementFeature.ModLoaders.Contains(runtime.Distribution) ? layout.StagedModsDirectory : null,
                layout.ActiveWorld,
                layout.StagedWorldsDirectory,
                layout.FileOwner,
                runtime.LevelSource == MinecraftPropertySource.File
                    ? new ServerSettingsFile(runtime.Service, layout.DataDirectory, ServerPropertiesFile, layout.FileOwner)
                    : null,
                ModFileExtension,
                WorldMarkerFile,
                "A ZIP of mod .jar files at its root.",
                "A ZIP with one Minecraft world: level.dat at the archive root or directly inside one folder.")
            : null;

    public Task<ContentValidationResult> ValidateModsAsync(
        string normalizedConfigurationJson,
        IWorkspaceDirectory extracted,
        IReadOnlyList<PackageFile> files,
        CancellationToken cancellationToken)
    {
        var runtime = MinecraftRuntime.Load(normalizedConfigurationJson);
        return runtime is null
            ? Task.FromResult(new ContentValidationResult([], [new UploadIssue("mods_unsupported", "This server does not support mods.")], []))
            : MinecraftModInspector.ValidateAsync(runtime.Distribution, extracted, files, cancellationToken);
    }

    public ContentValidationResult ValidateWorld(string normalizedConfigurationJson, IReadOnlyList<PackageFile> files) =>
        MinecraftWorldInspector.Validate(files);

    public string? ReadActiveWorld(string configurationFileContent) =>
        PropertiesFile.Read(configurationFileContent, LevelNameProperty);

    public string WriteActiveWorld(string configurationFileContent, string worldName) =>
        PropertiesFile.Write(configurationFileContent, LevelNameProperty, worldName);

    private static bool IsConfigurable(string value) => value.Contains("{{", StringComparison.Ordinal);

    private static UploadIssue Issue(string message, string property) =>
        new("adapter_configuration_invalid", message, Property: property);

    private static string Shorten(string value) =>
        value.Length <= 64 ? value : value[..64] + "...";
}
