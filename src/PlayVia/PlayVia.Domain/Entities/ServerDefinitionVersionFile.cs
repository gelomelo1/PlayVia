namespace PlayVia.Domain.Entities;

// Logical per-version file: a normalized package-relative path that points
// at globally shared, immutable content (an Artifact).
public sealed class ServerDefinitionVersionFile : Entity
{
    public Guid ServerDefinitionVersionId { get; set; }
    public Guid ArtifactId { get; set; }

    public string Path { get; set; } = string.Empty;

    public ServerDefinitionVersion ServerDefinitionVersion { get; set; } = null!;
    public Artifact Artifact { get; set; } = null!;
}
