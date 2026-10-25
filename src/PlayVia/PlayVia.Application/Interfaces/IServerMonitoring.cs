using System.Text.Json;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Interfaces;

// Container/runtime-level snapshot of one server. Failures are reported in the
// snapshot and never change the server's lifecycle state.
public interface IContainerMonitor
{
    bool Supports(HostingMode hostingMode);

    Task<ContainerMonitorSnapshot> GetSnapshotAsync(
        ServerMonitorRequest request,
        CancellationToken cancellationToken);
}

// Game-specific snapshot through one protocol adapter (for example Minecraft
// Server List Ping). Reports only what the protocol actually provides.
public interface IGameMonitor
{
    // Stable adapter identifier used in monitoring configuration.
    string Type { get; }

    IReadOnlyList<ServerIssue> ValidateSettings(JsonElement settings);

    Task<GameMonitorSnapshot> GetSnapshotAsync(
        GameMonitorEndpoint endpoint,
        JsonElement settings,
        CancellationToken cancellationToken);
}

// Supported game monitor adapters; configuration may only select these.
public interface IGameMonitorRegistry
{
    IGameMonitor? Find(string type);

    MonitoringConfigurationParseResult Parse(string? monitoringConfigurationJson);
}

public sealed record MonitoringConfigurationParseResult(
    MonitoringConfiguration? Configuration,
    IReadOnlyList<ServerIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}

// Snapshots for many servers with bounded concurrency, short caching and
// per-server isolation of failures.
public interface IServerMonitoringService
{
    Task<IReadOnlyDictionary<Guid, ServerMonitoringSnapshot>> GetSnapshotsAsync(
        IReadOnlyList<ServerMonitorRequest> requests,
        CancellationToken cancellationToken);
}
