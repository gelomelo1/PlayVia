using Microsoft.Extensions.Options;
using PlayVia.Application.Interfaces;
using PlayVia.Infrastructure.Storage;

namespace PlayVia.Infrastructure.Workspaces;

// Durable, per-instance package directories under Storage:ServerDirectory:
//   <servers>/<instance id>/content and /control
// The directory name is derived from the instance ID only, so a restarted
// process finds the same workspace again.
public sealed class LocalServerWorkspaceStore(
    IOptions<LocalStorageOptions> options) : IServerWorkspaceStore
{
    public async Task<IWorkspaceDirectory> CreateAsync(
        Guid serverInstanceId,
        CancellationToken cancellationToken)
    {
        await DeleteAsync(serverInstanceId, cancellationToken);
        IWorkspaceDirectory workspace = new LocalWorkspaceDirectory(
            serverInstanceId, PathOf(serverInstanceId), retainOnDispose: true);
        return workspace;
    }

    public Task<IWorkspaceDirectory?> OpenAsync(
        Guid serverInstanceId,
        CancellationToken cancellationToken)
    {
        var path = PathOf(serverInstanceId);
        IWorkspaceDirectory? workspace = Directory.Exists(path)
            ? new LocalWorkspaceDirectory(serverInstanceId, path, retainOnDispose: true)
            : null;
        return Task.FromResult(workspace);
    }

    public async Task DeleteAsync(Guid serverInstanceId, CancellationToken cancellationToken)
    {
        var path = PathOf(serverInstanceId);
        for (var attempt = 1; Directory.Exists(path); attempt++)
        {
            try
            {
                Directory.Delete(path, recursive: true);
            }
            catch (Exception exception) when (
                attempt < 3 && exception is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), cancellationToken);
            }
        }
    }

    private string PathOf(Guid serverInstanceId) =>
        Path.Combine(options.Value.ResolveServerDirectory(), serverInstanceId.ToString("N"));
}
