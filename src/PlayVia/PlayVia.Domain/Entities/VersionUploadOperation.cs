using PlayVia.Domain.Enums;
using PlayVia.Domain.Interfaces;

namespace PlayVia.Domain.Entities;

// Durable status of one server-definition-version upload. It is distinct from
// ServerOperation, which tracks server-instance operations.
public sealed class VersionUploadOperation : Entity, IOwnedEntity
{
    public Guid OwnerUserId { get; set; }

    public Guid? ServerDefinitionId { get; set; }
    public Guid? ServerDefinitionVersionId { get; set; }

    public string RequestedVersion { get; set; } = string.Empty;

    public VersionUploadStatus Status { get; set; }
        = VersionUploadStatus.Running;

    public VersionUploadStage Stage { get; set; }
        = VersionUploadStage.Received;

    public string StageCode { get; set; } = string.Empty;
    public string StatusMessage { get; set; } = string.Empty;

    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public string IssuesJson { get; set; } = "[]";

    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    public ApplicationUser OwnerUser { get; set; } = null!;
    public ServerDefinition? ServerDefinition { get; set; }
    public ServerDefinitionVersion? ServerDefinitionVersion { get; set; }
}
