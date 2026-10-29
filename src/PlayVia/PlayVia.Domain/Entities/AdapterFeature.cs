using PlayVia.Domain.Enums;

namespace PlayVia.Domain.Entities;

// One independently registered capability of an adapter (reference data).
// Registration is metadata only; a version must declare the feature and pass
// verification before any server may use it.
public sealed class AdapterFeature : Entity
{
    public Guid GameAdapterId { get; set; }

    // Stable identifier, unique per adapter, e.g. "tps".
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public FeatureCategory Category { get; set; }
    public FeatureKind Kind { get; set; }

    // Stable position among the adapter's features; the UI never reorders
    // features by support or by response order.
    public int DisplayOrder { get; set; }

    public RegistryStatus Status { get; set; } = RegistryStatus.Available;

    // Human-readable runtime requirements shown when the feature is unavailable.
    public string Requirements { get; set; } = string.Empty;

    // Unit of a metric feature (for example "ms"); empty otherwise.
    public string Unit { get; set; } = string.Empty;

    public GameAdapter GameAdapter { get; set; } = null!;
    public ICollection<ServerDefinitionVersionFeature> VersionFeatures { get; set; } = [];
}
