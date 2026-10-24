using PlayVia.Application.Dtos.VersionUploads;

namespace PlayVia.Application.Interfaces;

// Persistence boundary of the upload pipeline. SaveVersionAsync is one atomic
// database transaction; physical files are handled by IArtifactBlobStore.
public interface IVersionUploadRepository : IArtifactReferenceLookup
{
    // Verifies the owner may upload to the target and that the version label,
    // game and slug are usable. Failures are returned as issues, and do not
    // reveal whether a definition belongs to someone else.
    Task<TargetResolution> ResolveTargetAsync(
        Guid ownerUserId,
        Guid? serverDefinitionId,
        NewServerDefinitionData? newDefinition,
        string version,
        CancellationToken cancellationToken);

    // Existing artifact records for the hashes (content identity only).
    Task<IReadOnlyDictionary<string, BlobInfo>> GetArtifactsByHashAsync(
        IReadOnlyCollection<string> hashes,
        CancellationToken cancellationToken);

    // Creates the definition (when new), version, missing artifacts and file
    // mappings atomically. Throws VersionUploadException on a conflict.
    Task<SavedVersion> SaveVersionAsync(
        SaveVersionCommand command,
        CancellationToken cancellationToken);
}

public sealed record TargetResolution(
    DefinitionTarget? Target,
    IReadOnlyList<UploadIssue> Issues)
{
    public bool IsValid => Target is not null && Issues.Count == 0;
}
