namespace PlayVia.Domain.Entities;

// Globally shared, immutable file content identified by its SHA-256. It carries
// no owner, path or authorization data; those live on the version file mapping.
public sealed class Artifact : Entity
{
    public string Sha256 { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public long SizeBytes { get; set; }

    public ICollection<ServerDefinitionVersionFile> VersionFiles { get; set; } = [];
}
