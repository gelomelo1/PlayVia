namespace PlayVia.Application.Dtos.VersionUploads;

// Verified file content staged for publication. StagingReference is opaque to
// the application layer.
public sealed record StagedBlob(
    string Sha256,
    long SizeBytes,
    string StagingReference);

public sealed record BlobInfo(
    string Sha256,
    string StorageKey,
    long SizeBytes);

public sealed record BlobPublication(
    BlobInfo Blob,
    // False when identical content was already published.
    bool Created);

// A package file with its server-calculated SHA-256.
public sealed record HashedPackageFile(
    string Path,
    long SizeBytes,
    string Sha256);

public sealed record DefinitionTarget(
    Guid? ServerDefinitionId,
    long ExistingLogicalBytes,
    // External catalog identity of the definition's game ("provider:id").
    string? GameKey = null);

public sealed record SaveVersionCommand(
    Guid OwnerUserId,
    Guid? ServerDefinitionId,
    NewServerDefinitionData? NewServerDefinition,
    string Version,
    string ChangeNotes,
    IReadOnlyList<string> Tags,
    bool Publish,
    string UserManifestJson,
    string ResolvedManifestJson,
    int ManifestSchemaVersion,
    IReadOnlyList<HashedPackageFile> Files,
    IReadOnlyDictionary<string, BlobInfo> Blobs,
    string? MonitoringConfigurationJson = null,
    Adapters.VerifiedAdapterConfiguration? Adapter = null);

public sealed record SavedVersion(
    Guid ServerDefinitionId,
    Guid ServerDefinitionVersionId);
