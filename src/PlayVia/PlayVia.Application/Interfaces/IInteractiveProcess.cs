namespace PlayVia.Application.Interfaces;

public enum ProcessStream
{
    StandardOutput = 0,
    StandardError = 1
}

// A chunk of output exactly as it was read; it may end mid-line (for example
// a shell prompt). Output is untrusted; sanitize it before showing it.
public sealed record ProcessOutput(ProcessStream Stream, string Text);

// A long-running process inside a server's runtime (an interactive shell or a
// log follower), started with fixed arguments chosen by the backend.
// Disposing it ends the process: input is closed first so a shell can exit
// on its own, then the process tree is killed.
public interface IInteractiveProcess : IAsyncDisposable
{
    // Output in the order it was read; completes when the process has exited
    // and both streams are drained. May be enumerated once.
    IAsyncEnumerable<ProcessOutput> ReadOutputAsync(CancellationToken cancellationToken);

    Task WriteAsync(string text, CancellationToken cancellationToken);

    // Completes with the exit code once the process has exited.
    Task<int> Exited { get; }
}
