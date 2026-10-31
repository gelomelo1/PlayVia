using System;
using PlayVia.Domain.Enums;

namespace PlayVia.Domain.Entities;

public sealed class ServerOperation : Entity
{
    public Guid ServerInstanceId { get; set; }

    // Null lehet rendszer által kezdeményezett műveletnél.
    public Guid? RequestedByUserId { get; set; }

    public ServerOperationType Type { get; set; }

    public ServerOperationStatus Status { get; set; }
        = ServerOperationStatus.Pending;

    // User-facing pipeline progress. On failure Stage keeps the stage that failed.
    public ServerOperationStage Stage { get; set; }
        = ServerOperationStage.Queued;

    public string StageCode { get; set; } = string.Empty;
    public string StatusMessage { get; set; } = string.Empty;

    public Guid CorrelationId { get; set; } = Guid.CreateVersion7();
    public string? IdempotencyKey { get; set; }

    public string PayloadJson { get; set; } = "{}";
    public string? ResultJson { get; set; }

    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }

    // Safe, user-facing findings such as a cleanup failure after the primary error.
    public string IssuesJson { get; set; } = "[]";

    // Set by the owner to cancel a pending operation or a running shutdown
    // countdown; the executor acknowledges it before anything irreversible.
    public DateTimeOffset? CancellationRequestedAt { get; set; }

    // When a warned (scheduled) shutdown executes; set when the in-game
    // warning starts, so the owner sees the remaining time.
    public DateTimeOffset? ScheduledFor { get; set; }

    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    public ServerInstance ServerInstance { get; set; } = null!;
    public ApplicationUser? RequestedByUser { get; set; }

    public bool IsActive =>
        Status is ServerOperationStatus.Pending or ServerOperationStatus.Running;
}
