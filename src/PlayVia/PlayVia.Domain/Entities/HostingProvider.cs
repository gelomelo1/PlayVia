namespace PlayVia.Domain.Entities;

// An infrastructure provider integration (for example Hetzner, AWS or Azure)
// that a hosting mode may use. Independent of HostingMode: a BYOC target and a
// PlayVia-hosted target can both use one provider. Rows are reference data.
public sealed class HostingProvider : Entity
{
    // Stable, lowercase identifier used by provider integrations.
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    // False until an integration for the provider exists and is enabled.
    public bool IsEnabled { get; set; }

    public ICollection<DeploymentTarget> DeploymentTargets { get; set; } = [];
}
