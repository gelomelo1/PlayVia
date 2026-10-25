using PlayVia.Domain.Enums;
using PlayVia.Domain.Interfaces;

namespace PlayVia.Domain.Entities;

// Saved Create Server wizard selections. A draft never owns infrastructure:
// saving or deleting it creates or removes no instance, container or operation.
// Its values are re-validated when it is launched.
public sealed class ServerDraft : Entity, IOwnedEntity
{
    public Guid OwnerUserId { get; set; }

    public Guid ServerDefinitionVersionId { get; set; }

    public string Name { get; set; } = string.Empty;

    // User-provided values keyed by manifest field ID; may be incomplete.
    public string ConfigurationJson { get; set; } = "{}";

    public HostingMode HostingMode { get; set; } = HostingMode.Test;

    // Optional selections for hosting modes that need them.
    public Guid? DeploymentTargetId { get; set; }
    public Guid? HostingProviderId { get; set; }

    public ApplicationUser OwnerUser { get; set; } = null!;
    public ServerDefinitionVersion ServerDefinitionVersion { get; set; } = null!;
    public HostingProvider? HostingProvider { get; set; }
}
