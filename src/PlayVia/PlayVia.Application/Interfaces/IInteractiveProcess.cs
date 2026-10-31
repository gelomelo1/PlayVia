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

// The size of a pseudo-terminal in character cells.
public readonly record struct TerminalSize(int Columns, int Rows)
{
    public const int MaxColumns = 500;
    public const int MaxRows = 200;

    public static readonly TerminalSize Default = new(80, 24);

    public bool IsValid => Columns is >= 2 and <= MaxColumns && Rows is >= 1 and <= MaxRows;
}

// An interactive process attached to a pseudo-terminal (PTY) inside a
// container. Output is the raw terminal stream, including control sequences
// and standard error (the terminal merges both). Disposing it ends the process
// and every process started from it.
public interface ITerminalProcess : IInteractiveProcess
{
    // Changes the window size; the terminal sends SIGWINCH to the foreground program.
    Task ResizeAsync(TerminalSize size, CancellationToken cancellationToken);
}
