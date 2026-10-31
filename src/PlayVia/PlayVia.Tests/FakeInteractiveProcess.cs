using System.Runtime.CompilerServices;
using System.Threading.Channels;
using PlayVia.Application.Interfaces;

namespace PlayVia.Tests;

// A scripted long-running process: tests emit output, observe input and end it.
// As a terminal process it also records the window sizes it was given.
internal sealed class FakeInteractiveProcess : ITerminalProcess
{
    private readonly Channel<ProcessOutput> output = Channel.CreateUnbounded<ProcessOutput>();
    private readonly TaskCompletionSource<int> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<string> Inputs { get; } = [];
    public List<TerminalSize> Sizes { get; } = [];

    // Writes "$ " prompts and echoes input like an interactive shell would.
    public Func<string, string?>? Respond { get; set; }

    public bool Disposed { get; private set; }

    public Task<int> Exited => exited.Task;

    public void Emit(string text, ProcessStream stream = ProcessStream.StandardOutput) =>
        output.Writer.TryWrite(new ProcessOutput(stream, text));

    public void Exit(int code)
    {
        output.Writer.TryComplete();
        exited.TrySetResult(code);
    }

    public async IAsyncEnumerable<ProcessOutput> ReadOutputAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var chunk in output.Reader.ReadAllAsync(cancellationToken))
        {
            yield return chunk;
        }
    }

    public Task WriteAsync(string text, CancellationToken cancellationToken)
    {
        if (exited.Task.IsCompleted)
        {
            throw new InvalidOperationException("The process has exited.");
        }

        Inputs.Add(text);
        if (Respond?.Invoke(text) is { } response)
        {
            Emit(response);
        }

        return Task.CompletedTask;
    }

    public Task ResizeAsync(TerminalSize size, CancellationToken cancellationToken)
    {
        if (exited.Task.IsCompleted)
        {
            throw new InvalidOperationException("The process has exited.");
        }

        Sizes.Add(size);
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        Exit(-1);
        return ValueTask.CompletedTask;
    }
}
