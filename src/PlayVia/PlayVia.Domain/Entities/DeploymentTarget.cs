using System;
using PlayVia.Domain.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Domain.Entities;

public sealed class DeploymentTarget : Entity, IOwnedEntity
{
    public Guid OwnerUserId { get; set; }

    // Null when the hosting mode needs no external provider (Local, Test).
    public Guid? HostingProviderId { get; set; }

    public string Name { get; set; } = string.Empty;

    public HostingMode HostingMode { get; set; }
        = HostingMode.Local;

    public DeploymentTargetStatus Status { get; set; }
        = DeploymentTargetStatus.Pending;

    public string ConfigurationJson { get; set; } = "{}";

    public ApplicationUser OwnerUser { get; set; } = null!;
    public HostingProvider? HostingProvider { get; set; }
    public Agent? Agent { get; set; }
    public ICollection<ServerInstance> ServerInstances { get; set; } = [];
}
