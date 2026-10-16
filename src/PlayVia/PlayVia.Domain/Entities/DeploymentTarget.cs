using System;
using PlayVia.Domain.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Domain.Entities;

public sealed class DeploymentTarget : Entity, IOwnedEntity
{
    public Guid OwnerUserId { get; set; }

    public string Name { get; set; } = string.Empty;

    public DeploymentTargetType Type { get; set; }
        = DeploymentTargetType.Local;

    public DeploymentTargetStatus Status { get; set; }
        = DeploymentTargetStatus.Pending;

    public string ConfigurationJson { get; set; } = "{}";

    public ApplicationUser OwnerUser { get; set; } = null!;
    public Agent? Agent { get; set; }
    public ICollection<ServerInstance> ServerInstances { get; set; } = [];
}
