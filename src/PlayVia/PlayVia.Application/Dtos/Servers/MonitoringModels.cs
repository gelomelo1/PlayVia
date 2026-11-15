using System.Text.Json;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Servers;

// Parsed ServerDefinitionVersion.MonitoringConfigurationJson, e.g.
// { "game": { "type": "<game monitor type>", "service": "<Compose service>", "port": 27015 } }
public sealed record MonitoringConfiguration(GameMonitorConfiguration? Game);

public sealed record GameMonitorConfiguration(
    string Type,
    // Compose service and container port the game listens on.
    string Service,
    int Port,
    // Adapter-specific settings, validated by the adapter. Undefined when absent.
    JsonElement Settings);

public sealed record GameMonitorEndpoint(string Host, int Port);

public sealed record ServerMonitorRequest(
    Guid ServerInstanceId,
    HostingMode HostingMode,
    string? RuntimeId,
    bool IsRunning,
    MonitoringConfiguration? Configuration);

public sealed record ContainerMonitorSnapshot(
    MonitoringAvailability Availability,
    string? Message,
    ServerRuntimeObservation? Observation,
    DateTimeOffset? ObservedAt);

public sealed record GameMonitorSnapshot(
    MonitoringAvailability Availability,
    string? Message,
    int? OnlinePlayers = null,
    int? MaxPlayers = null,
    string? Version = null,
    int? Protocol = null,
    string? Motd = null,
    int? ResponseTimeMs = null,
    DateTimeOffset? ObservedAt = null)
{
    public static GameMonitorSnapshot Unavailable(
        MonitoringAvailability availability,
        string message,
        DateTimeOffset? observedAt = null) =>
        new(availability, message, ObservedAt: observedAt);
}

public sealed record ServerMonitoringSnapshot(
    ContainerMonitorSnapshot Container,
    GameMonitorSnapshot Game,
    string? GameMonitorType);
