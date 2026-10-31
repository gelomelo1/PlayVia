using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services.Adapters.Minecraft;

// One independently registered capability of the Minecraft adapter. Evaluate
// decides from verified runtime facts only; it never assumes support because
// the adapter is Minecraft.
public interface IMinecraftFeature
{
    string Key { get; }

    FeatureEvaluation Evaluate(MinecraftRuntime runtime);
}

// A feature whose value is read live through the server console.
public interface IMinecraftMetricFeature : IMinecraftFeature
{
    Task<MetricReading> ReadAsync(MinecraftConsoleSession console, CancellationToken cancellationToken);
}

// Memoizes command output for one metrics collection, so features that share
// a command (TPS and MSPT both use /tick query) run it once.
public sealed class MinecraftConsoleSession(IGameConsole console, TimeProvider timeProvider)
{
    private readonly Dictionary<string, Task<string>> results = new(StringComparer.Ordinal);

    public DateTimeOffset Now => timeProvider.GetUtcNow();

    public Task<string> RunAsync(string command, CancellationToken cancellationToken)
    {
        if (!results.TryGetValue(command, out var result))
        {
            result = console.ExecuteAsync(MinecraftRuntime.ConsoleArguments(command), cancellationToken);
            results[command] = result;
        }

        return result;
    }
}

internal static class MinecraftRequirements
{
    public static readonly MinecraftVersion TickCommand = new(1, 20, 3);
    public static readonly MinecraftVersion ExecuteCommand = new(1, 13, 0);

    // /paper chunkinfo was verified against Paper 26.3 (the 26.x release line).
    public static readonly MinecraftVersion PaperChunkInfo = new(26, 1, 0);

    public const string RconRequirement = "requires RCON to be enabled and configured for this server";

    public static FeatureEvaluation Verified(string key, string reason) =>
        new(key, FeatureVerification.Verified, reason);

    public static FeatureEvaluation Unsupported(string key, string reason) =>
        new(key, FeatureVerification.Unsupported, reason);

    public static string? ConsoleProblem(MinecraftRuntime runtime) =>
        runtime.HasConsole
            ? null
            : runtime.IsItzgImage
                ? "RCON is disabled in this package (ENABLE_RCON), and this feature " + RconRequirement + "."
                : "This feature " + RconRequirement + ", and PlayVia can only verify the RCON console (rcon-cli) of the itzg/minecraft-server image.";

    public static string? VersionProblem(MinecraftRuntime runtime, MinecraftVersion minimum, string what) =>
        runtime.UnverifiedReason is { } unverified
            ? unverified
            : runtime.IsAtLeast(minimum)
                ? null
                : $"{what} requires Minecraft {minimum} or newer; this version declares {runtime.GameVersion}.";

    public static async Task<MetricReading> ReadAsync(
        string key,
        MinecraftConsoleSession console,
        string command,
        Func<string, double?> parse,
        CancellationToken cancellationToken)
    {
        try
        {
            var output = await console.RunAsync(command, cancellationToken);
            if (parse(output) is { } value)
            {
                return new MetricReading(key, MetricState.Available, value, null, console.Now);
            }

            // Reported as unsupported rather than guessed: this runtime lacks the command.
            return MinecraftConsoleParser.IsUnknownCommand(output)
                ? new MetricReading(key, MetricState.Unsupported, null,
                    $"The server does not know the command '{command}', so this runtime cannot report this value.", console.Now)
                : new MetricReading(key, MetricState.Unavailable, null,
                    "The server's response could not be interpreted.", console.Now);
        }
        catch (GameConsoleException exception)
        {
            return new MetricReading(key, MetricState.Unavailable, null, exception.Message, console.Now);
        }
    }
}

// Server List Ping is read by the game monitor, not the console.
public sealed class MinecraftPlayerCountFeature : IMinecraftFeature
{
    public string Key => FeatureKeys.PlayerCount;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        runtime.HasSlpMonitor
            ? MinecraftRequirements.Verified(Key, "Read with Server List Ping from the game service.")
            : MinecraftRequirements.Unsupported(Key,
                $"Requires a minecraft-slp game monitor for the service '{runtime.Service}' in the monitoring configuration.");
}

public sealed class MinecraftPlayerListFeature : IMinecraftFeature
{
    public string Key => FeatureKeys.PlayerList;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        MinecraftRequirements.ConsoleProblem(runtime) is { } problem
            ? MinecraftRequirements.Unsupported(Key, problem)
            : MinecraftRequirements.Verified(Key, "Read with the list command through rcon-cli.");

    public async Task<PlayerListReading> ReadAsync(MinecraftConsoleSession console, CancellationToken cancellationToken)
    {
        try
        {
            var list = MinecraftConsoleParser.ParseList(await console.RunAsync("list", cancellationToken));
            return list is null
                ? new PlayerListReading(MetricState.Unavailable, null, null, [], "The server's player list could not be interpreted.")
                : new PlayerListReading(MetricState.Available, list.Online, list.Max, list.Names, null);
        }
        catch (GameConsoleException exception)
        {
            return new PlayerListReading(MetricState.Unavailable, null, null, [], exception.Message);
        }
    }
}

public sealed class MinecraftTpsFeature : IMinecraftMetricFeature
{
    public string Key => FeatureKeys.Tps;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        (MinecraftRequirements.ConsoleProblem(runtime) ??
         MinecraftRequirements.VersionProblem(runtime, MinecraftRequirements.TickCommand, "TPS")) is { } problem
            ? MinecraftRequirements.Unsupported(Key, problem)
            : MinecraftRequirements.Verified(Key, "Derived from /tick query.");

    public Task<MetricReading> ReadAsync(MinecraftConsoleSession console, CancellationToken cancellationToken) =>
        MinecraftRequirements.ReadAsync(
            Key, console, "tick query", output => MinecraftConsoleParser.ParseTickQuery(output)?.TicksPerSecond, cancellationToken);
}

public sealed class MinecraftMsptFeature : IMinecraftMetricFeature
{
    public string Key => FeatureKeys.Mspt;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        (MinecraftRequirements.ConsoleProblem(runtime) ??
         MinecraftRequirements.VersionProblem(runtime, MinecraftRequirements.TickCommand, "MSPT")) is { } problem
            ? MinecraftRequirements.Unsupported(Key, problem)
            : MinecraftRequirements.Verified(Key, "Read from /tick query.");

    public Task<MetricReading> ReadAsync(MinecraftConsoleSession console, CancellationToken cancellationToken) =>
        MinecraftRequirements.ReadAsync(
            Key, console, "tick query", output => MinecraftConsoleParser.ParseTickQuery(output)?.AverageTickMilliseconds, cancellationToken);
}

public sealed class MinecraftLoadedEntitiesFeature : IMinecraftMetricFeature
{
    public string Key => FeatureKeys.LoadedEntities;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        (MinecraftRequirements.ConsoleProblem(runtime) ??
         MinecraftRequirements.VersionProblem(runtime, MinecraftRequirements.ExecuteCommand, "Entity counting")) is { } problem
            ? MinecraftRequirements.Unsupported(Key, problem)
            : MinecraftRequirements.Verified(Key, "Counted with /execute if entity @e.");

    public Task<MetricReading> ReadAsync(MinecraftConsoleSession console, CancellationToken cancellationToken) =>
        MinecraftRequirements.ReadAsync(
            Key, console, "execute if entity @e", output => MinecraftConsoleParser.ParseEntityCount(output), cancellationToken);
}

// Vanilla, Fabric, Quilt, Forge and NeoForge have no command that reports
// loaded chunks. Paper's /paper chunkinfo does (verified on Paper 26.3);
// Purpur, a Paper fork, could not be verified and is not claimed.
public sealed class MinecraftLoadedChunksFeature : IMinecraftMetricFeature
{
    public const string Command = "paper chunkinfo";

    public string Key => FeatureKeys.LoadedChunks;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime)
    {
        if ((MinecraftRequirements.ConsoleProblem(runtime) ?? runtime.UnverifiedReason) is { } problem)
        {
            return MinecraftRequirements.Unsupported(Key, problem);
        }

        if (runtime.Distribution != MinecraftDistribution.Paper)
        {
            return MinecraftRequirements.Unsupported(Key,
                $"Loaded chunks are read with /{Command}, which only Paper servers provide; {runtime.Distribution} has no " +
                "command that reports them." +
                (runtime.Distribution == MinecraftDistribution.Purpur ? " Purpur has not been verified by PlayVia." : string.Empty));
        }

        return MinecraftRequirements.VersionProblem(runtime, MinecraftRequirements.PaperChunkInfo, $"/{Command}") is { } version
            ? MinecraftRequirements.Unsupported(Key, version + " PlayVia verified its output on Paper 26.x only.")
            : MinecraftRequirements.Verified(Key, $"Read with /{Command} through RCON (the total of all loaded worlds).");
    }

    public Task<MetricReading> ReadAsync(MinecraftConsoleSession console, CancellationToken cancellationToken) =>
        MinecraftRequirements.ReadAsync(
            Key, console, Command, output => MinecraftConsoleParser.ParseChunkInfo(output), cancellationToken);
}

// The MOTD is a server.properties entry that Minecraft reads at startup; no
// console command changes it on a running server. It can only be managed
// when the itzg image keeps the file's value on every start.
public sealed class MinecraftMotdFeature : IMinecraftFeature
{
    public string Key => FeatureKeys.Motd;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime)
    {
        if (!runtime.IsItzgImage || runtime.Layout is null)
        {
            return MinecraftRequirements.Unsupported(Key,
                "PlayVia knows where the MOTD is stored and how it is applied only for server.properties in the " +
                "itzg/minecraft-server image's data volume.");
        }

        return runtime.MotdSource switch
        {
            MinecraftPropertySource.File => MinecraftRequirements.Verified(Key,
                $"Changed in {runtime.Layout.DataDirectory}/server.properties (only the motd entry); takes effect after a " +
                "restart because Minecraft has no command that changes the MOTD of a running server."),
            MinecraftPropertySource.Environment => MinecraftRequirements.Unsupported(Key,
                "The package sets MOTD in the container environment, which the image writes to server.properties on every " +
                "start, so a changed MOTD would be lost."),
            MinecraftPropertySource.Configurable => MinecraftRequirements.Unsupported(Key,
                "The MOTD is a configuration field of this server definition; change it on the Config tab."),
            MinecraftPropertySource.Custom => MinecraftRequirements.Unsupported(Key,
                "The package customizes server.properties (CUSTOM_SERVER_PROPERTIES or SERVER_PROPERTIES), so PlayVia " +
                "cannot verify that a changed MOTD is kept."),
            _ => MinecraftRequirements.Unsupported(Key, "This version was verified before PlayVia could manage the MOTD.")
        };
    }
}

public sealed class MinecraftPlayerHistoryFeature(MinecraftPlayerCountFeature playerCount) : IMinecraftFeature
{
    public string Key => FeatureKeys.PlayerHistory;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        playerCount.Evaluate(runtime).Verification == FeatureVerification.Verified
            ? MinecraftRequirements.Verified(Key, "PlayVia records the Server List Ping player count periodically.")
            : MinecraftRequirements.Unsupported(Key, "Requires the player-count feature.");
}

public sealed class MinecraftGracefulShutdownFeature : IMinecraftFeature
{
    public string Key => FeatureKeys.GracefulShutdown;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        runtime.IsItzgImage
            ? MinecraftRequirements.Verified(Key, "The itzg/minecraft-server image saves and stops the server on a stop signal.")
            : MinecraftRequirements.Unsupported(Key,
                "PlayVia can only verify save-on-stop behavior for the itzg/minecraft-server image.");
}

public sealed class MinecraftGameCommandsFeature : IMinecraftFeature
{
    public string Key => FeatureKeys.GameCommands;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        MinecraftRequirements.ConsoleProblem(runtime) is { } problem
            ? MinecraftRequirements.Unsupported(Key, problem)
            : MinecraftRequirements.Verified(Key, "Commands are sent through rcon-cli inside the game container.");
}

// Administration through the console: one validated command per action.
public sealed class MinecraftPlayerKickFeature : IMinecraftFeature
{
    public string Key => FeatureKeys.PlayerKick;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        MinecraftRequirements.ConsoleProblem(runtime) is { } problem
            ? MinecraftRequirements.Unsupported(Key, problem)
            : MinecraftRequirements.Verified(Key, "Players are kicked with the kick command through rcon-cli.");
}

public sealed class MinecraftWhitelistFeature : IMinecraftFeature
{
    public string Key => FeatureKeys.Whitelist;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        MinecraftRequirements.ConsoleProblem(runtime) is { } problem
            ? MinecraftRequirements.Unsupported(Key, problem)
            : MinecraftRequirements.Verified(Key, "Managed with the whitelist command through rcon-cli.");
}

public sealed class MinecraftPlayerMessagesFeature : IMinecraftFeature
{
    public string Key => FeatureKeys.PlayerMessages;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        MinecraftRequirements.ConsoleProblem(runtime) is { } problem
            ? MinecraftRequirements.Unsupported(Key, problem)
            : MinecraftRequirements.Verified(Key, "Sent with the say and tell commands through rcon-cli.");
}

// op and deop change permissions; the list is read from ops.json, whose
// location is known only for the itzg layout.
public sealed class MinecraftOperatorsFeature : IMinecraftFeature
{
    public string Key => FeatureKeys.Operators;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime)
    {
        if (MinecraftRequirements.ConsoleProblem(runtime) is { } problem)
        {
            return MinecraftRequirements.Unsupported(Key, problem);
        }

        return runtime.Layout is null
            ? MinecraftRequirements.Unsupported(Key,
                "PlayVia knows where ops.json is stored only for the itzg/minecraft-server folder layout.")
            : MinecraftRequirements.Verified(Key,
                $"Changed with op and deop through rcon-cli; listed from {runtime.Layout.DataDirectory}/ops.json.");
    }
}

// The itzg image writes the server log to the container output.
public sealed class MinecraftServerLogsFeature : IMinecraftFeature
{
    public string Key => FeatureKeys.ServerLogs;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        runtime.IsItzgImage
            ? MinecraftRequirements.Verified(Key, "The itzg/minecraft-server image writes the game log to the container output.")
            : MinecraftRequirements.Unsupported(Key,
                "PlayVia can only verify that the itzg/minecraft-server image writes the game log to the container output.");
}

public sealed class MinecraftManagedConfigurationFeature : IMinecraftFeature
{
    public string Key => FeatureKeys.ManagedConfiguration;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime) =>
        runtime.IsItzgImage
            ? MinecraftRequirements.Verified(Key,
                "The itzg/minecraft-server image applies its environment to server.properties on every start.")
            : MinecraftRequirements.Unsupported(Key,
                "PlayVia cannot verify how this image applies changed settings to files in its persistent storage.");
}

public sealed class MinecraftModManagementFeature : IMinecraftFeature
{
    public static readonly MinecraftDistribution[] ModLoaders =
    [
        MinecraftDistribution.Fabric, MinecraftDistribution.Quilt, MinecraftDistribution.Forge, MinecraftDistribution.NeoForge
    ];

    public string Key => FeatureKeys.ModManagement;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime)
    {
        if (!runtime.IsItzgImage || runtime.Layout is null)
        {
            return MinecraftRequirements.Unsupported(Key,
                runtime.UnverifiedReason ?? "PlayVia knows the mods folder layout only for the itzg/minecraft-server image.");
        }

        if (runtime.UnverifiedReason is { } unverified)
        {
            return MinecraftRequirements.Unsupported(Key, unverified);
        }

        return runtime.Distribution switch
        {
            MinecraftDistribution.Vanilla => MinecraftRequirements.Unsupported(Key, "Vanilla servers do not load mods."),
            MinecraftDistribution.Paper or MinecraftDistribution.Purpur => MinecraftRequirements.Unsupported(Key,
                "Paper and Purpur load plugins, not mods; plugin management is not available."),
            _ => MinecraftRequirements.Verified(Key,
                $"{runtime.Distribution} loads mods from {runtime.Layout.ModsDirectory}; uploads are staged in {runtime.Layout.StagedModsDirectory}.")
        };
    }
}

public sealed class MinecraftWorldManagementFeature : IMinecraftFeature
{
    public string Key => FeatureKeys.WorldManagement;

    public FeatureEvaluation Evaluate(MinecraftRuntime runtime)
    {
        if (!runtime.IsItzgImage || runtime.Layout is null)
        {
            return MinecraftRequirements.Unsupported(Key,
                runtime.UnverifiedReason ?? "PlayVia knows the world folder layout only for the itzg/minecraft-server image.");
        }

        if (runtime.UnverifiedReason is { } unverified)
        {
            return MinecraftRequirements.Unsupported(Key, unverified);
        }

        return runtime.Distribution switch
        {
            MinecraftDistribution.Paper or MinecraftDistribution.Purpur => MinecraftRequirements.Unsupported(Key,
                "Paper and Purpur store the Nether and the End in separate folders; switching such worlds safely is not supported."),
            _ => MinecraftRequirements.Verified(Key, (runtime.LevelSource switch
            {
                MinecraftPropertySource.File =>
                    $"Every world keeps its folder name: the active world is the folder that level-name in " +
                    $"{runtime.Layout.DataDirectory}/server.properties names, and switching worlds changes only that entry.",
                MinecraftPropertySource.Environment =>
                    $"The package fixes the world folder with LEVEL, which the image writes to server.properties on every " +
                    $"start, so the active world is always stored as {runtime.Layout.DataDirectory}/{runtime.Layout.ActiveWorld}.",
                _ =>
                    (runtime.LevelSource is null
                        ? "This version was verified before PlayVia could keep world names, so"
                        : "The package customizes server.properties, so") +
                    $" the active world is always stored as {runtime.Layout.DataDirectory}/{runtime.Layout.ActiveWorld}."
            }) + $" Uploads are staged in {runtime.Layout.StagedWorldsDirectory}.")
        };
    }
}
