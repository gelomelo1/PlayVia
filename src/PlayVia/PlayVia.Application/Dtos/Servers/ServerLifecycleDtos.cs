using System.Text.Json;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Servers;

// User-facing lifecycle status of a server card. Derived from the active
// operation (work in progress) and the observed runtime state; never stored.
public enum ServerLifecycleStatus
{
    Creating = 0,
    Starting = 1,
    Running = 2,
    Stopping = 3,
    Stopped = 4,
    Deleting = 5,
    Failed = 6,
    Unknown = 7,
    Restarting = 8,
    // A configuration, mod or world change is in progress.
    Updating = 9
}

public enum ServerOperationStepState
{
    Pending = 0,
    Active = 1,
    Completed = 2,
    Failed = 3
}

/// <summary>Starts the creation workflow of a new server.</summary>
public sealed record CreateServerRequest(
    Guid ServerDefinitionVersionId,
    string Name,
    IReadOnlyDictionary<string, JsonElement>? Configuration,
    HostingMode HostingMode,
    Guid? DeploymentTargetId = null,
    // When set, the owned draft is removed in the same transaction.
    Guid? DraftId = null,
    // Client-generated key that makes repeated submissions return the same operation.
    string? IdempotencyKey = null);

/// <summary>Optional idempotency key for start, stop and delete requests.</summary>
public sealed record ServerOperationRequest(string? IdempotencyKey = null);

/// <summary>An accepted (not completed) lifecycle operation.</summary>
public sealed record ServerOperationAcceptedDto(
    Guid ServerId,
    Guid OperationId,
    ServerOperationType Type,
    ServerOperationStatus Status,
    string Message);

/// <summary>A safe, user-facing finding about an operation or request.</summary>
public sealed record ServerIssue(
    string Code,
    string Message,
    string? Property = null);

public sealed record ServerOperationStepDto(
    ServerOperationStage Stage,
    string Code,
    string Label,
    ServerOperationStepState State);

/// <summary>Persisted progress of one lifecycle operation.</summary>
public sealed record ServerOperationProgressDto(
    Guid OperationId,
    ServerOperationType Type,
    ServerOperationStatus Status,
    ServerOperationStage Stage,
    string StageCode,
    string Message,
    IReadOnlyList<ServerOperationStepDto> Steps,
    string? ErrorCode,
    string? ErrorMessage,
    IReadOnlyList<ServerIssue> Issues,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    // When a warned stop or restart executes (set while players are warned).
    DateTimeOffset? ScheduledFor = null,
    // What the operation reported when it finished, for example warnings
    // that could not be delivered or a shutdown that had to be forced.
    IReadOnlyList<string>? Notes = null);
