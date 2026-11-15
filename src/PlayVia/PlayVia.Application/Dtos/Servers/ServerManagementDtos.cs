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

/// <summary>What the server's definition version says about a registered feature.</summary>
public enum FeatureVersionSupport
{
    // Declared and verified when the version was uploaded.
    Verified = 0,
    // Declared, but verification failed.
    Unsupported = 1,
    // The version declares an adapter, but not this feature.
    NotDeclared = 2,
    // The version declares no adapter, so nothing was verified.
    NotVerified = 3
}

/// <summary>
/// One registered adapter feature as it applies to this server: registry
/// metadata (identity, kind, stable order), whether the adapter implements it,
/// what the pinned version verified, and whether it can be used right now.
/// </summary>
public sealed record ServerFeatureDto(
    string Key,
    string Name,
    string Description,
    FeatureCategory Category,
    FeatureKind Kind,
    // Stable registry order; clients sort by it and never by support.
    int DisplayOrder,
    // The adapter's code implements the feature.
    bool Implemented,
    FeatureVersionSupport VersionSupport,
    FeatureAvailability Availability,
    // Safe explanation whenever Availability is not Available.
    string? Reason,
    string Unit,
    bool RequiresRunningServer,
    // What the feature needs (from the registry), for example an enabled game console.
    string Requirements = "");

/// <summary>
/// A platform capability of the hosting runtime (not of the game adapter),
/// such as the container command line or container resource metrics.
/// </summary>
public sealed record RuntimeCapabilityDto(
    FeatureAvailability Availability,
    string? Reason);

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
    string? ShutdownNotice,
    // How long players are warned, and how long a graceful stop may take
    // before the container is forced to stop.
    int ShutdownWarningSeconds = 300,
    int GracefulStopTimeoutSeconds = 60,
    // The longest warning message the owner can add to the countdown.
    int MaxWarningMessageLength = 0,
    // Maintenance mode (the container without the game) can be started or ended.
    bool CanStartMaintenance = false,
    bool CanStopMaintenance = false);

/// <summary>The game version: as reported by the running server, and as declared by the version.</summary>
public sealed record ServerGameVersionDto(string? Reported, string? Declared);

/// <summary>
/// The server's connection endpoint. Values are set only when the runtime
/// reports a reachable endpoint; otherwise UnavailableReason explains why.
/// </summary>
public sealed record ServerConnectionDto(
    string? IpAddress,
    int? Port,
    // "IP:port".
    string? Address,
    string? UnavailableReason,
    // How the endpoint can be reached, for example only from the local machine.
    string? Note);

/// <summary>Billing of the server; never an invented amount.</summary>
public sealed record ServerBillingDto(
    bool Available,
    decimal? MonthlyCost,
    string? Currency,
    string Message);

/// <summary>Where and on what the server runs, described for its hosting mode.</summary>
public sealed record ServerHostingDto(
    HostingMode HostingMode,
    string Provider,
    string Region,
    string Instance,
    ServerBillingDto Billing);

/// <summary>Everything the server details page shows besides live statistics.</summary>
public sealed record ServerDetailsDto(
    ServerCardDto Server,
    ServerDefinitionReferenceDto Definition,
    ServerAdapterDto? Adapter,
    ServerGameVersionDto GameVersion,
    ServerConnectionDto Connection,
    ServerHostingDto Hosting,
    // Every registered adapter feature, in registry order.
    IReadOnlyList<ServerFeatureDto> Features,
    // Platform capabilities of the hosting runtime, independent of the adapter.
    RuntimeCapabilityDto ContainerTerminal,
    RuntimeCapabilityDto ResourceMetrics,
    // The file manager works while the server is stopped as well.
    RuntimeCapabilityDto FileManager,
    ServerManagementActionsDto Actions,
    long ConfigurationRevision,
    DateTimeOffset? RunningSince,
    DateTimeOffset GeneratedAt,
    // The game's player-name and message rules; null without an administration adapter.
    ServerAdministrationRulesDto? Administration = null);

/// <summary>What the game accepts as player names and messages; the backend validates every request.</summary>
public sealed record ServerAdministrationRulesDto(int MaxPlayerNameLength, int MaxMessageLength, string PlayerNameHint);

/// <summary>
/// One query-type feature and its current value. Value is the number reported
/// by the server (with Maximum where the game reports one, such as slots), and
/// Items lists names where the feature returns a list. Nothing is estimated.
/// </summary>
public sealed record ServerStatisticDto(
    ServerFeatureDto Feature,
    MetricState State,
    double? Value,
    double? Maximum,
    IReadOnlyList<string> Items,
    string? Message,
    DateTimeOffset? ObservedAt);

/// <summary>Every query-type feature of the server in registry order, read live.</summary>
public sealed record ServerLiveStatisticsDto(
    IReadOnlyList<ServerStatisticDto> Statistics,
    DateTimeOffset GeneratedAt);

/// <summary>
/// The latest CPU and memory measurement of the server's containers. CPU is a
/// percentage of one CPU core (it can exceed 100 with several cores).
/// </summary>
public sealed record ServerResourceUsageDto(
    RuntimeCapabilityDto Capability,
    MetricState State,
    double? CpuPercent,
    long? MemoryUsageBytes,
    long? MemoryLimitBytes,
    double? MemoryPercent,
    string? Message,
    DateTimeOffset? ObservedAt);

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

public sealed record KickPlayerRequest(string Player, string? Message);

/// <summary>A broadcast when Player is null, otherwise a private message.</summary>
public sealed record SendMessageRequest(string? Player, string Message);

public sealed record WhitelistChangeRequest(WhitelistAction Action, string? Player);

public sealed record OperatorChangeRequest(OperatorAction Action, string Player);

/// <summary>
/// The game's feedback to an administrative action. Succeeded is null when
/// the feedback could not be interpreted; Message is the sanitized feedback.
/// </summary>
public sealed record GameActionResultDto(
    string Command,
    bool? Succeeded,
    string Message,
    DateTimeOffset ExecutedAt);

public sealed record ServerWhitelistDto(
    ServerFeatureDto Feature,
    IReadOnlyList<string> Players,
    // Set when the feature is available but the list could not be read.
    string? Message,
    DateTimeOffset? ObservedAt);

public sealed record ServerOperatorDto(string Name, int? Level);

public sealed record ServerOperatorsDto(
    ServerFeatureDto Feature,
    IReadOnlyList<ServerOperatorDto> Operators,
    string? Message,
    DateTimeOffset? ObservedAt);

public sealed record ServerLogDto(
    ServerFeatureDto Feature,
    IReadOnlyList<string> Lines,
    bool Truncated,
    string? Message,
    DateTimeOffset? ObservedAt);

/// <summary>Start, stop and restart options; mode and warning apply to stop and restart.</summary>
public sealed record ServerShutdownRequest(
    ShutdownMode Mode = ShutdownMode.Graceful,
    // Broadcast a five-minute in-game countdown before a graceful shutdown.
    bool WarnPlayers = false,
    string? IdempotencyKey = null,
    // The owner's message broadcast with every countdown warning.
    string? WarningMessage = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public ServerRestartOptions Options => new(Mode, WarnPlayers, WarningMessage);
}

/// <summary>
/// How a running server is shut down when a change needs a restart: a graceful
/// stop now, a graceful stop after a five-minute in-game warning (with an
/// optional message), or an immediate kill as an explicit fallback.
/// </summary>
public sealed record ServerRestartOptions(
    ShutdownMode Mode = ShutdownMode.Graceful,
    bool WarnPlayers = false,
    string? WarningMessage = null);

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
    string? IdempotencyKey = null,
    // How a running server is restarted to apply the change (graceful when omitted).
    ServerRestartOptions? Restart = null);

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
    string? ListingError,
    // What an upload must contain, in the game's terms (from the adapter).
    string? UploadHint = null);

public sealed record ServerWorldDto(
    string Name,
    bool IsActive,
    DateTimeOffset? ModifiedAt);

public sealed record ServerWorldsDto(
    ServerFeatureDto Feature,
    // The active world's folder name, as the server's configuration names it.
    string? ActiveWorld,
    IReadOnlyList<ServerWorldDto> Worlds,
    ContentUploadLimitsDto Limits,
    string? ListingError,
    // True when every world keeps its own folder name while it is active;
    // false when the package fixes the active folder name (ActiveWorld), so
    // an activated world is stored under that name.
    bool KeepsWorldNames = false,
    // What an upload must contain, in the game's terms (from the adapter).
    string? UploadHint = null);

public sealed record ModChangeRequest(
    string FileName,
    BackupDecision Backup,
    string? IdempotencyKey = null,
    ServerRestartOptions? Restart = null);

public sealed record WorldActivationRequest(
    string Name,
    // Confirms that the active world is moved aside (kept, not deleted).
    bool ConfirmReplace,
    BackupDecision Backup,
    string? IdempotencyKey = null,
    ServerRestartOptions? Restart = null,
    // The name the current active world is kept under in the staging folder;
    // its current folder name when omitted. It must not exist there yet.
    string? PreviousWorldName = null);

// Deletes a staged mod (file name) or staged world (world name). Active
// content cannot be deleted; deactivate it or switch worlds first.
public sealed record StagedContentDeletionRequest(
    string Name,
    // Confirms that the staged item is removed permanently.
    bool ConfirmDelete,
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

/// <summary>
/// The message of the day: as configured in the server's configuration file
/// and as the running server reports it in the server list.
/// </summary>
public sealed record ServerMotdDto(
    ServerFeatureDto Feature,
    string? Configured,
    // Formatting removed, as reported by the game monitor; null when not running or not monitored.
    string? Live,
    // Changes are read by the game at startup only, so they need a restart.
    bool AppliesAfterRestart,
    // The running server still shows a different MOTD than the configured one.
    bool RestartPending,
    int MaxLength,
    // Set when the feature is available but the file could not be read.
    string? ReadError,
    // How the game reads the MOTD and how PlayVia changes it (from the adapter).
    string ApplyBehavior,
    int MaxLines = 1,
    // What may be entered, in the game's terms (from the adapter).
    string? InputHelp = null);

public sealed record UpdateMotdRequest(
    string Motd,
    // How a running server is restarted to apply the change.
    ServerRestartOptions? Restart = null,
    string? IdempotencyKey = null);
