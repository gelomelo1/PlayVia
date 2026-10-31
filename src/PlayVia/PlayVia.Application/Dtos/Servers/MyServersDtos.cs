using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Servers;

public enum MonitoringAvailability
{
    Available = 0,
    // The server is not running, so nothing was queried.
    NotRunning = 1,
    // The server definition version declares no monitor of this kind.
    NotConfigured = 2,
    // The hosting mode or adapter cannot provide this information.
    NotSupported = 3,
    Unreachable = 4,
    Timeout = 5,
    InvalidResponse = 6,
    Unavailable = 7
}

/// <summary>Everything the My Servers page shows, including aggregates.</summary>
public sealed record MyServersOverviewDto(
    MyServersSummaryDto Summary,
    IReadOnlyList<ServerCardDto> Servers,
    DateTimeOffset GeneratedAt);

public sealed record MyServersSummaryDto(
    int TotalServers,
    int RunningServers,
    int OnlinePlayers,
    MonthlyCostEstimateDto EstimatedMonthlyCost);

/// <summary>Billing is not implemented; this value is a placeholder.</summary>
public sealed record MonthlyCostEstimateDto(
    decimal Amount,
    string Currency,
    bool IsPlaceholder,
    string Note);

public sealed record ServerCardDto(
    Guid Id,
    string Name,
    ServerGameDto Game,
    ServerDefinitionInfoDto Definition,
    HostingMode HostingMode,
    ServerDesiredState DesiredState,
    ServerRuntimeState RuntimeState,
    ServerLifecycleStatus Status,
    // Calculated by the backend at request time; null unless running.
    long? UptimeSeconds,
    ServerOperationProgressDto? CurrentOperation,
    // The latest operation when it failed, so failures stay visible.
    ServerOperationProgressDto? LastFailedOperation,
    ServerActionsDto Actions,
    ServerMonitoringDto Monitoring,
    DateTimeOffset CreatedAt,
    // The latest operation when it succeeded with notes for the owner (for
    // example a graceful stop that had to be forced), so they stay visible.
    ServerOperationProgressDto? LastNotedOperation = null,
    // Since when the server runs in maintenance mode; null otherwise.
    DateTimeOffset? MaintenanceSince = null);

public sealed record ServerGameDto(
    Guid Id,
    string Name,
    string CoverImage);

public sealed record ServerDefinitionInfoDto(
    Guid Id,
    string Name,
    Guid VersionId,
    string Version);

/// <summary>Operations the backend would currently accept.</summary>
public sealed record ServerActionsDto(
    bool CanStart,
    bool CanStop,
    bool CanDelete,
    bool CanRestart,
    bool CanStartMaintenance = false,
    bool CanStopMaintenance = false);

public sealed record ServerMonitoringDto(
    ContainerMonitoringDto Container,
    GameMonitoringDto Game);

public sealed record ContainerMonitoringDto(
    MonitoringAvailability Availability,
    string? Message,
    bool? IsRunning,
    string? Health,
    double? CpuPercent,
    long? MemoryUsageBytes,
    long? MemoryLimitBytes,
    DateTimeOffset? ObservedAt);

public sealed record GameMonitoringDto(
    MonitoringAvailability Availability,
    string? Message,
    string? MonitorType,
    int? OnlinePlayers,
    int? MaxPlayers,
    string? Version,
    int? Protocol,
    string? Motd,
    int? ResponseTimeMs,
    DateTimeOffset? ObservedAt);
