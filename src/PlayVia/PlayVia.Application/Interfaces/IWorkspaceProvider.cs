using PlayVia.Application.Dtos.VersionUploads;

namespace PlayVia.Application.Interfaces;

// A disposable, isolated directory of package files owned by one operation.
//
// Stream ownership: every stream returned by OpenReadAsync/CreateAsync is
// owned and must be disposed by the caller. Disposing the workspace removes
// all of its content and is idempotent.
public interface IWorkspaceDirectory : IAsyncDisposable
{
    Guid OperationId { get; }

    // relativePath must be a normalized package-relative path.
    Task<Stream> OpenReadAsync(string relativePath, CancellationToken cancellationToken);

    // Creates or replaces a file, creating parent folders as needed.
    Task<Stream> CreateAsync(string relativePath, CancellationToken cancellationToken);
}

public interface IWorkspaceProvider
{
    Task<IWorkspaceDirectory> CreateAsync(
        Guid operationId,
        string purpose,
        CancellationToken cancellationToken);
}
