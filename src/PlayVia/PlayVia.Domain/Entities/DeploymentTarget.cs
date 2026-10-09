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

    public Agent? Agent { get; set; }
}
