using PlayVia.Application.Dtos.VersionUploads;

namespace PlayVia.Application.Interfaces;

// Individual immutable file contents addressed by SHA-256. Callers never see
// or assume a filesystem path; implementations may be object storage.
public interface IArtifactBlobStore
{
    // Looks up published content and claims it for the operation, so a
    // concurrent compensating cleanup cannot remove it before the commit.
    Task<BlobInfo?> FindAsync(
        Guid operationId,
        string sha256,
        CancellationToken cancellationToken);

    // Re-hashes the stored content and compares it with its identity.
    Task<bool> VerifyIntegrityAsync(string sha256, CancellationToken cancellationToken);

    // Copies content into operation-specific staging while computing its hash.
    // Throws if the bytes do not match the expected hash or size.
    // The content stream stays owned by the caller.
    Task<StagedBlob> StageAsync(
        Guid operationId,
        Stream content,
        string expectedSha256,
        long expectedSize,
        CancellationToken cancellationToken);

    // Atomically publishes staged content under its hash; identical existing
    // content is verified and reused instead of replaced.
    Task<BlobPublication> PublishAsync(
        Guid operationId,
        StagedBlob staged,
        CancellationToken cancellationToken);

    Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken);

    // Success: discards staging and releases the operation's claims; content stays.
    Task CompleteOperationAsync(Guid operationId, CancellationToken cancellationToken);

    // Failure: discards staging and deletes blobs this operation created, but
    // only those that are unreferenced and not claimed by another operation.
    Task AbortOperationAsync(
        Guid operationId,
        IArtifactReferenceLookup references,
        CancellationToken cancellationToken);

    // Recovery for interrupted operations: removes stale staging and unreferenced
    // blobs older than the minimum age.
    Task CleanupAbandonedAsync(
        TimeSpan minimumAge,
        IArtifactReferenceLookup references,
        CancellationToken cancellationToken);
}

public interface IArtifactReferenceLookup
{
    Task<bool> IsReferencedAsync(string sha256, CancellationToken cancellationToken);
}
