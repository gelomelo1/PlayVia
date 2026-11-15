using PlayVia.Domain.Enums;

namespace PlayVia.Domain.Entities;

// Registered game-server adapter (reference data). The implementation lives in
// code behind IGameAdapter and is matched by Key; nothing is loaded from rows.
public sealed class GameAdapter : Entity
{
    // Stable, lowercase identifier of the adapter (its code implementation's Key).
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public RegistryStatus Status { get; set; } = RegistryStatus.Available;

    // Human-readable statement of which games and runtimes the adapter serves.
    public string Applicability { get; set; } = string.Empty;

    // External catalog games ("provider:id") the adapter may be used for.
    public List<string> SupportedGames { get; set; } = [];

    public ICollection<AdapterFeature> Features { get; set; } = [];
    public ICollection<ServerDefinitionVersion> ServerDefinitionVersions { get; set; } = [];
}
