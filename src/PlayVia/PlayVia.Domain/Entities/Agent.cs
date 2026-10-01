using System;
using PlayVia.Domain.Common;
using PlayVia.Domain.Enums;

namespace PlayVia.Domain.Entities;

public sealed class Agent : Entity
{
    public Guid DeploymentTargetId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;

    public AgentStatus Status { get; set; } = AgentStatus.Pending;

    public string? Version { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }

    public DeploymentTarget DeploymentTarget { get; set; } = null!;
}
