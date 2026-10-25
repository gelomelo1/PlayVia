namespace PlayVia.Application.Interfaces;

// Durable package directories of server instances. Unlike IWorkspaceProvider
// workspaces, disposing a returned directory keeps its content; only
// DeleteAsync removes it.
public interface IServerWorkspaceStore
{
    // Replaces any previous content of the instance's workspace with an empty one.
    Task<IWorkspaceDirectory> CreateAsync(Guid serverInstanceId, CancellationToken cancellationToken);

    // The retained workspace, or null when it does not exist.
    Task<IWorkspaceDirectory?> OpenAsync(Guid serverInstanceId, CancellationToken cancellationToken);

    // Idempotent.
    Task DeleteAsync(Guid serverInstanceId, CancellationToken cancellationToken);
}
