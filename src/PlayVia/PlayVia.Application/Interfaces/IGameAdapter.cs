using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;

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

    // Arguments that broadcast a message to players (shutdown countdowns), or null.
    IReadOnlyList<string>? BroadcastCommand(string normalizedConfigurationJson, string message);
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
