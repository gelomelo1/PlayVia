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

    public Guid CorrelationId { get; set; } = Guid.CreateVersion7();
    public string? IdempotencyKey { get; set; }

    public string PayloadJson { get; set; } = "{}";
    public string? ResultJson { get; set; }

    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }

    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    public ServerInstance ServerInstance { get; set; } = null!;
    public ApplicationUser? RequestedByUser { get; set; }
}