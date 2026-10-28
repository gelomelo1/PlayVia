using System.Text.Json;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Games;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Servers;

/// <summary>Whether a feature can be used on this server right now, and why not.</summary>
public enum FeatureAvailability
{
    Available = 0,
    // The definition version does not declare it, or it failed verification.
    Unsupported = 1,
    // Supported, but not usable now (hosting mode, server state, registry status).
    Unavailable = 2,
    // The version predates feature verification; PlayVia does not know.
    Unknown = 3,
    ComingSoon = 4
}

public sealed record ServerFeatureDto(
    string Key,
    string Name,
    string Description,
    FeatureCategory Category,
    FeatureAvailability Availability,
    // Safe explanation whenever Availability is not Available.
    string? Reason,
    string Unit,
    bool RequiresRunningServer);

public sealed record ServerAdapterDto(
    string Key,
    string Name,
    RegistryStatus Status,
    DateTimeOffset? FeaturesVerifiedAt);

public sealed record ServerDefinitionReferenceDto(
    Guid Id,
    string Name,
    Guid VersionId,
    string Version,
    PublisherType PublisherType,
    // Platform-published definitions are official; this is not a capability guarantee.
    bool IsOfficial);

/// <summary>Operations the backend would currently accept, with reasons when not.</summary>
public sealed record ServerManagementActionsDto(
    bool CanStart,
    bool CanStop,
    bool CanRestart,
    bool CanDelete,
    // Graceful stop/restart (save-friendly) is verified for this server.
    bool GracefulShutdownSupported,
    // An in-game five-minute warning can be broadcast before stopping.
    bool ShutdownCountdownSupported,
    // The current operation is a pending operation or a running countdown.
    bool CanCancelCurrentOperation,
    string? ShutdownNotice);

/// <summary>Everything the server details page shows besides live metrics.</summary>
public sealed record ServerDetailsDto(
    ServerCardDto Server,
    ServerDefinitionReferenceDto Definition,
    ServerAdapterDto? Adapter,
    IReadOnlyList<ServerFeatureDto> Features,
    ServerManagementActionsDto Actions,
    long ConfigurationRevision,
    DateTimeOffset? RunningSince,
    DateTimeOffset GeneratedAt);

public sealed record ServerMetricDto(
    string Key,
    string Label,
    string Unit,
    MetricState State,
    double? Value,
    string? Message,
    DateTimeOffset? ObservedAt);

public sealed record ServerPlayersDto(
    MetricState State,
    int? OnlinePlayers,
    int? MaxPlayers,
    IReadOnlyList<string> Names,
    // Whether names come from a verified player-list feature.
    bool NamesSupported,
    string? Message);

/// <summary>Live metrics read from the running server; never invented.</summary>
public sealed record ServerMetricsDto(
    IReadOnlyList<ServerMetricDto> Metrics,
    ServerPlayersDto Players,
    DateTimeOffset GeneratedAt);

public sealed record MetricPointDto(DateTimeOffset ObservedAt, double Value);

/// <summary>Recorded observations of one metric over a time range.</summary>
public sealed record ServerMetricHistoryDto(
    string Metric,
    string Label,
    string Unit,
    DateTimeOffset From,
    DateTimeOffset To,
    int SampleIntervalSeconds,
    FeatureAvailability Availability,
    string? Message,
    IReadOnlyList<MetricPointDto> Points);

/// <summary>A game console command; it never reaches a host or container shell.</summary>
public sealed record ConsoleCommandRequest(string Command);

public sealed record ConsoleCommandResultDto(
    string Command,
    string Output,
    bool Truncated,
    DateTimeOffset ExecutedAt);

/// <summary>Start, stop and restart options; mode and warning apply to stop and restart.</summary>
public sealed record ServerShutdownRequest(
    ShutdownMode Mode = ShutdownMode.Graceful,
    // Broadcast a five-minute in-game countdown before a graceful shutdown.
    bool WarnPlayers = false,
    string? IdempotencyKey = null);

/// <summary>
/// The explicit backup choice of a change to persistent data. The backup is a
/// mock: it records the request only. Without it, ProceedWithoutBackup must be
/// true to confirm that the change may be irreversible.
/// </summary>
public sealed record BackupDecision(bool BackupRequested, bool ProceedWithoutBackup);

public sealed record ServerConfigurationDto(
    long Revision,
    IReadOnlyList<CreateServerConfigFieldDto> Fields,
    string? Warning,
    ServerFeatureDto Feature,
    string ApplyBehavior,
    IReadOnlyList<string> Limitations);

public sealed record UpdateServerConfigurationRequest(
    IReadOnlyDictionary<string, JsonElement> Configuration,
    long ExpectedRevision,
    BackupDecision Backup,
    string? IdempotencyKey = null);

public sealed record ServerContentItemDto(
    string Name,
    long? SizeBytes,
    DateTimeOffset? ModifiedAt,
    string? Details);

public sealed record ContentUploadLimitsDto(
    long MaxArchiveBytes,
    long MaxTotalUncompressedBytes,
    int MaxEntryCount);

public sealed record ServerModsDto(
    ServerFeatureDto Feature,
    string? ActiveDirectory,
    string? StagedDirectory,
    IReadOnlyList<ServerContentItemDto> Active,
    IReadOnlyList<ServerContentItemDto> Staged,
    ContentUploadLimitsDto Limits,
    // Set when the feature is available but the files could not be listed.
    string? ListingError);

public sealed record ServerWorldDto(
    string Name,
    bool IsActive,
    DateTimeOffset? ModifiedAt);

public sealed record ServerWorldsDto(
    ServerFeatureDto Feature,
    string? ActiveWorld,
    IReadOnlyList<ServerWorldDto> Worlds,
    ContentUploadLimitsDto Limits,
    string? ListingError);

public sealed record ModChangeRequest(
    string FileName,
    BackupDecision Backup,
    string? IdempotencyKey = null);

public sealed record WorldActivationRequest(
    string Name,
    // Confirms that the active world is moved aside (kept, not deleted).
    bool ConfirmReplace,
    BackupDecision Backup,
    string? IdempotencyKey = null);

/// <summary>An accepted upload: its validated files are staged by the operation.</summary>
public sealed record ContentUploadAcceptedDto(
    ServerOperationAcceptedDto Operation,
    IReadOnlyList<ServerContentItemDto> Files,
    IReadOnlyList<string> Notes);

public sealed record ServerBackupDto(
    Guid Id,
    ServerBackupStatus Status,
    string Reason,
    bool IsMock,
    Guid? OperationId,
    DateTimeOffset CreatedAt);

/// <summary>Backups are mocked: no data is copied and nothing can be restored.</summary>
public sealed record ServerBackupsDto(
    bool IsMock,
    string Notice,
    IReadOnlyList<ServerBackupDto> Backups);
