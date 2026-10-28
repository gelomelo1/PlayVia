using Microsoft.Extensions.Options;
using PlayVia.Application.Interfaces;
using PlayVia.Infrastructure.Storage;

namespace PlayVia.Infrastructure.Workspaces;

// Validated mod and world uploads waiting for their operation:
//   <servers>/uploads/<upload id>/content
// Directory names derive from the upload ID only; client file names never
// become host paths because the files were already normalized on extraction.
public sealed class LocalServerUploadStore(IOptions<LocalStorageOptions> options) : IServerUploadStore
{
    public const string DirectoryName = "uploads";

    public Task<IWorkspaceDirectory> CreateAsync(Guid uploadId, CancellationToken cancellationToken)
    {
        var path = PathOf(uploadId);
        if (Directory.Exists(path))
        {
            throw new InvalidOperationException("The upload already exists.");
        }

        IWorkspaceDirectory workspace = new LocalWorkspaceDirectory(uploadId, path, retainOnDispose: true);
        return Task.FromResult(workspace);
    }

    public Task<IWorkspaceDirectory?> OpenAsync(Guid uploadId, CancellationToken cancellationToken)
    {
        var path = PathOf(uploadId);
        IWorkspaceDirectory? workspace = Directory.Exists(path)
            ? new LocalWorkspaceDirectory(uploadId, path, retainOnDispose: true)
            : null;
        return Task.FromResult(workspace);
    }

    public Task DeleteAsync(Guid uploadId, CancellationToken cancellationToken)
    {
        var path = PathOf(uploadId);
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }

        return Task.CompletedTask;
    }

    private string PathOf(Guid uploadId) =>
        Path.Combine(options.Value.ResolveServerDirectory(), DirectoryName, uploadId.ToString("N"));
}
