using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Servers;

// Persistence-boundary models of the server lifecycle; not API responses.

// A version that may be used for a new server, with its pinned contracts.
public sealed record LaunchableVersion(
    Guid VersionId,
    Guid ServerDefinitionId,
    Guid GameId,
    string UserManifestJson,
    string ResolvedManifestJson,
    string? MonitoringConfigurationJson);

public sealed record NewServerCommand(
    Guid OwnerUserId,
    Guid ServerDefinitionVersionId,
    string Name,
    string ConfigurationJson,
    HostingMode HostingMode,
    Guid? DeploymentTargetId,
    Guid? DraftId,
    string? IdempotencyKey,
    string PayloadJson);

public sealed record ServerOperationCommand(
    Guid OwnerUserId,
    Guid ServerInstanceId,
    ServerOperationType Type,
    string? IdempotencyKey,
    string PayloadJson = "{}",
    // Saved with the operation for UpdateConfiguration requests.
    ConfigurationChange? Configuration = null);

public enum ClaimOutcome
{
    Claimed = 0,
    // Already claimed by an executor that may have been interrupted.
    AlreadyRunning = 1,
    Finished = 2,
    NotFound = 3
}

public sealed record ClaimResult(ClaimOutcome Outcome, ServerOperationExecution? Execution);

// Everything an executor needs to run one claimed operation.
public sealed record ServerOperationExecution(
    Guid OperationId,
    ServerOperationType Type,
    ServerOperationStage Stage,
    Guid CorrelationId,
    Guid ServerInstanceId,
    Guid OwnerUserId,
    HostingMode HostingMode,
    string? RuntimeId,
    ServerRuntimeState RuntimeState,
    ServerDesiredState DesiredState,
    string ConfigurationJson,
    Guid ServerDefinitionVersionId,
    string UserManifestJson,
    string? ResolvedManifestJson,
    string? MonitoringConfigurationJson,
    // Loaded for Create and UpdateConfiguration operations only.
    IReadOnlyList<ServerPackageFile> Files,
    string PayloadJson = "{}",
    long ConfigurationRevision = 1,
    string? AdapterConfigurationJson = null,
    IReadOnlyList<string>? VerifiedFeatures = null,
    DateTimeOffset? MaintenanceSince = null);

public sealed record ServerOperationFailure(
    ServerOperationStage Stage,
    string ErrorCode,
    string Message,
    IReadOnlyList<ServerIssue> Issues,
    bool Cancelled);

public sealed record ServerOperationEntry(
    Guid Id,
    ServerOperationType Type,
    ServerOperationStatus Status,
    ServerOperationStage Stage,
    string StageCode,
    string StatusMessage,
    string? ErrorCode,
    string? ErrorMessage,
    string IssuesJson,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? CompletedAt,
    string PayloadJson = "{}",
    DateTimeOffset? CancellationRequestedAt = null,
    DateTimeOffset? ScheduledFor = null,
    string? ResultJson = null);

public sealed record ServerCardEntry(
    Guid Id,
    string Name,
    Guid GameId,
    string GameExternalProvider,
    string GameExternalId,
    Guid ServerDefinitionId,
    string ServerDefinitionName,
    Guid ServerDefinitionVersionId,
    string Version,
    HostingMode HostingMode,
    ServerDesiredState DesiredState,
    ServerRuntimeState RuntimeState,
    string? RuntimeId,
    DateTimeOffset? RunningSince,
    DateTimeOffset? DeletedAt,
    string? MonitoringConfigurationJson,
    DateTimeOffset CreatedAt,
    ServerOperationEntry? LatestOperation,
    DateTimeOffset? MaintenanceSince = null);

public sealed record SaveDraftCommand(
    Guid ServerDefinitionVersionId,
    string Name,
    string ConfigurationJson,
    HostingMode HostingMode,
    Guid? DeploymentTargetId,
    Guid? HostingProviderId);

public sealed record ServerDraftEntry(
    Guid Id,
    string Name,
    Guid GameId,
    string GameExternalProvider,
    string GameExternalId,
    Guid ServerDefinitionId,
    string ServerDefinitionName,
    Guid ServerDefinitionVersionId,
    string Version,
    string ConfigurationJson,
    HostingMode HostingMode,
    Guid? DeploymentTargetId,
    Guid? HostingProviderId,
    bool IsVersionLaunchable,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);
