using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;

namespace PlayVia.Application.Interfaces;

// Code implementation of a registered adapter, matched by Key to its database
// registry row. Validation is static: it checks a version's declared runtime
// and features against the package, never against a running server.
public interface IGameAdapter
{
    string Key { get; }

    // Feature keys this implementation can evaluate; must match the registry.
    IReadOnlyCollection<string> ImplementedFeatures { get; }

    AdapterValidationResult Validate(AdapterValidationContext context);

    // The adapter-defined Compose service of a normalized configuration, or
    // null when the configuration cannot be read.
    string? GetService(string normalizedConfigurationJson);

    // The game version the version declares (for example a release number or
    // "latest"), or null when it declares none.
    string? GetDeclaredGameVersion(string normalizedConfigurationJson);

    // Removes the game's own text formatting codes from output that is shown
    // as plain text (console replies, logs). Games without such codes keep
    // the text as it is.
    string RemoveFormatting(string text) => text;
}

// Administrative actions on a running game server (players, whitelist,
// operators, messages) and its log. Every client value is validated here and
// becomes one console argument; nothing reaches a shell.
public interface IGameAdministrationAdapter : IGameAdapter
{
    // What the game accepts as player names and messages, so clients can
    // guide input; the Plan methods remain the authority.
    AdministrationRules GetAdministrationRules(string normalizedConfigurationJson);

    ConsoleCommandPlan PlanKick(string normalizedConfigurationJson, string player, string? message);

    // A broadcast when player is null, otherwise a private message.
    ConsoleCommandPlan PlanMessage(string normalizedConfigurationJson, string? player, string message);

    ConsoleCommandPlan PlanWhitelist(string normalizedConfigurationJson, WhitelistAction action, string? player);

    ConsoleCommandPlan PlanOperator(string normalizedConfigurationJson, OperatorAction action, string player);

    IReadOnlyList<string> WhitelistListArguments(string normalizedConfigurationJson);

    // Null when the output cannot be interpreted.
    IReadOnlyList<string>? ParseWhitelist(string output);

    // Fixed arguments that print the operator list inside the game service.
    IReadOnlyList<string>? OperatorListArguments(string normalizedConfigurationJson);

    // Null when the output cannot be interpreted.
    IReadOnlyList<GameOperator>? ParseOperators(string output);

    // Interprets the console feedback of an action; Succeeded is null when the
    // feedback is not recognized.
    GameActionOutcome InterpretOutcome(string output);
}

// Live game data of a running server, read through the adapter's console.
// Values the server cannot provide are reported as unsupported, never invented.
public interface IGameRuntimeAdapter : IGameAdapter
{
    Task<IReadOnlyList<MetricReading>> ReadMetricsAsync(
        string normalizedConfigurationJson,
        IReadOnlySet<string> verifiedFeatures,
        IGameConsole console,
        CancellationToken cancellationToken);

    Task<PlayerListReading> ReadPlayersAsync(
        string normalizedConfigurationJson,
        IGameConsole console,
        CancellationToken cancellationToken);

    // The console arguments for one validated game command, or issues.
    ConsoleCommandPlan PlanCommand(string normalizedConfigurationJson, string command);

    // Arguments that broadcast a message to players (shutdown countdowns), or
    // null when the server cannot broadcast or the message is not allowed.
    IReadOnlyList<string>? BroadcastCommand(string normalizedConfigurationJson, string message);

    // A safe explanation of a console command that failed to run (for example
    // a rejected password or a disabled console), or null when not recognized.
    string? DescribeConsoleFailure(ContainerCommandResult result);
}

// Settings stored in the server's configuration files, such as the message
// of the day. Values are validated here; files are edited line by line.
public interface IGameSettingsAdapter : IGameAdapter
{
    // Where the MOTD is stored, or null when this version cannot change it.
    MotdSetting? GetMotdSetting(string normalizedConfigurationJson);

    MotdValidation ValidateMotd(string? motd);

    // The MOTD configured in the file's content, or null when it sets none.
    string? ReadMotd(string configurationFileContent);

    // The file's content with only the MOTD changed.
    string WriteMotd(string configurationFileContent, string motd);

    // The text the server list shows for a MOTD (formatting removed), to
    // compare a configured value with what the running server reports.
    string DisplayText(string motd);
}

// Mods and worlds kept in the server's persistent storage. Paths come only
// from the adapter's trusted layout, never from a client.
public interface IGameContentAdapter : IGameAdapter
{
    ContentLayout? GetLayout(string normalizedConfigurationJson);

    // Validates an extracted mod upload against the server's loader.
    Task<ContentValidationResult> ValidateModsAsync(
        string normalizedConfigurationJson,
        IWorkspaceDirectory extracted,
        IReadOnlyList<Dtos.VersionUploads.PackageFile> files,
        CancellationToken cancellationToken);

    // Validates an extracted world upload's folder structure.
    ContentValidationResult ValidateWorld(
        string normalizedConfigurationJson,
        IReadOnlyList<Dtos.VersionUploads.PackageFile> files);

    // The active world's folder name set in the content of the layout's
    // WorldNameFile, or null when the file sets none.
    string? ReadActiveWorld(string configurationFileContent);

    // The WorldNameFile content with only the active world's name changed.
    string WriteActiveWorld(string configurationFileContent, string worldName);
}

// Files in a server's persistent storage that the file manager must protect
// because they hold credentials (for example the console password).
public interface IGameFileAdapter : IGameAdapter
{
    IReadOnlyList<ProtectedServerFile> GetProtectedFiles(string normalizedConfigurationJson);

    // A Redacted file's content with the protected values replaced by
    // ProtectedServerFile.RedactedValue.
    string Redact(ProtectedServerFile file, string content);

    // Edited content of a Redacted file with every value still shown as
    // ProtectedServerFile.RedactedValue taken from the stored content.
    string Restore(ProtectedServerFile file, string editedContent, string storedContent);
}

public interface IGameAdapterRegistry
{
    IGameAdapter? Find(string key);

    IReadOnlyCollection<IGameAdapter> All { get; }
}

// Runs one console command of the server's game process. Throws
// GameConsoleException with a safe message on failure.
public interface IGameConsole
{
    Task<string> ExecuteAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}

// Reads the registry rows (adapters and their features).
public interface IAdapterRegistryRepository
{
    Task<RegisteredAdapter?> FindAdapterAsync(string key, CancellationToken cancellationToken);

    Task<IReadOnlyList<RegisteredAdapter>> GetAdaptersAsync(CancellationToken cancellationToken);
}

// Reads the services of a package's Compose source (YAML).
public interface IComposeServiceReader
{
    ComposeReadResult Read(string composeYaml);
}
