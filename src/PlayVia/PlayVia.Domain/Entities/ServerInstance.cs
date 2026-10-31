using System;
using PlayVia.Domain.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Domain.Entities;

public sealed class ServerInstance : Entity, IOwnedEntity, ISoftDeletable
{
    public Guid OwnerUserId { get; set; }

    public Guid ServerDefinitionVersionId { get; set; }
    public Guid DeploymentTargetId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string ConfigurationJson { get; set; } = "{}";
    public long ConfigurationRevision { get; set; } = 1;

    public ServerDesiredState DesiredState { get; set; }
        = ServerDesiredState.Stopped;

    public ServerRuntimeState RuntimeState { get; set; }
        = ServerRuntimeState.Unknown;

    // Opaque runtime handle (for Test mode the Compose project name).
    public string? RuntimeId { get; set; }
    public string RuntimeMetadataJson { get; set; } = "{}";

    // When the runtime was last verified running; null whenever it is not
    // running. The backend derives uptime from it.
    public DateTimeOffset? RunningSince { get; set; }

    // Since when the server's main container runs in maintenance mode (its
    // storage without the game); null otherwise. The game's runtime state is
    // stopped or failed meanwhile.
    public DateTimeOffset? MaintenanceSince { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public ApplicationUser OwnerUser { get; set; } = null!;
    public ServerDefinitionVersion ServerDefinitionVersion { get; set; }
        = null!;

    public DeploymentTarget DeploymentTarget { get; set; } = null!;
    public ICollection<ServerOperation> Operations { get; set; } = [];
    public ICollection<ServerMetricSample> MetricSamples { get; set; } = [];
    public ICollection<ServerBackup> Backups { get; set; } = [];
}
