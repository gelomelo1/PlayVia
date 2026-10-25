using PlayVia.Application.Interfaces;
using PlayVia.Domain.Validations;

namespace PlayVia.Infrastructure.Workspaces;

// A workspace rooted in a unique local directory:
//   <base>/content  package files (what the application sees)
//   <base>/control  runtime-owned files (never part of the package)
// Disposing deletes the whole base directory and is idempotent, unless the
// workspace is retained (durable server workspaces), in which case disposing
// only releases this handle.
public sealed class LocalWorkspaceDirectory : IWorkspaceDirectory
{
    private readonly string baseDirectory;
    private readonly bool retainOnDispose;
    private bool disposed;

    public LocalWorkspaceDirectory(Guid operationId, string baseDirectory, bool retainOnDispose = false)
    {
        OperationId = operationId;
        this.baseDirectory = baseDirectory;
        this.retainOnDispose = retainOnDispose;
        ContentPath = Path.Combine(baseDirectory, "content");
        ControlPath = Path.Combine(baseDirectory, "control");

        foreach (var directory in new[] { baseDirectory, ContentPath, ControlPath })
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(directory);
            }
            else
            {
                Directory.CreateDirectory(
                    directory,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
    }

    public Guid OperationId { get; }

    // Local-only details for infrastructure implementations such as the Docker runtime.
    internal string ContentPath { get; }
    internal string ControlPath { get; }

    public Task<Stream> OpenReadAsync(string relativePath, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        Stream stream = new FileStream(
            Resolve(relativePath),
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Task.FromResult(stream);
    }

    public Task<Stream> CreateAsync(string relativePath, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        var path = Resolve(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Stream stream = new FileStream(
            path,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            FileOptions.Asynchronous);
        return Task.FromResult(stream);
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        if (retainOnDispose || !Directory.Exists(baseDirectory))
        {
            return;
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(baseDirectory, recursive: true);
                return;
            }
            catch (Exception exception) when (
                attempt < 3 && exception is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt));
            }
        }
    }

    private string Resolve(string relativePath)
    {
        if (!PackagePathPolicy.IsNormalizedRelativePath(relativePath))
        {
            throw new ArgumentException("The path is not a normalized package-relative path.", nameof(relativePath));
        }

        var full = Path.GetFullPath(Path.Combine(ContentPath, relativePath));
        if (!full.StartsWith(ContentPath + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("The path escapes the workspace.", nameof(relativePath));
        }

        return full;
    }

    private void ThrowIfDisposed() =>
        ObjectDisposedException.ThrowIf(disposed, this);
}
