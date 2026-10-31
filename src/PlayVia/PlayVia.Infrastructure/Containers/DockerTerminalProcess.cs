using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;

namespace PlayVia.Infrastructure.Containers;

// A shell attached to a pseudo-terminal inside a container through a Docker
// exec instance. Output is pumped from the hijacked connection into a bounded
// channel (a slow reader blocks the pump, which applies back pressure through
// the daemon), decoded as UTF-8 across chunk boundaries. Disposing closes the
// connection and then removes every process the session started: Docker
// keeps exec processes running after their client disconnects.
internal sealed class DockerTerminalProcess : ITerminalProcess
{
    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(5);

    private readonly DockerEngineClient engine;
    private readonly string execId;
    private readonly Stream connection;
    private readonly Func<Task> killSessionProcesses;
    private readonly ILogger logger;
    private readonly Channel<ProcessOutput> output = Channel.CreateBounded<ProcessOutput>(
        new BoundedChannelOptions(64) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly SemaphoreSlim inputLock = new(1, 1);
    private readonly CancellationTokenSource stopping = new();
    private readonly TaskCompletionSource<int> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Task pump;
    private int disposed;

    public DockerTerminalProcess(
        DockerEngineClient engine,
        string execId,
        Stream connection,
        Func<Task> killSessionProcesses,
        ILogger logger)
    {
        this.engine = engine;
        this.execId = execId;
        this.connection = connection;
        this.killSessionProcesses = killSessionProcesses;
        this.logger = logger;
        pump = PumpAsync();
    }

    public Task<int> Exited => exited.Task;

    public async IAsyncEnumerable<ProcessOutput> ReadOutputAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var chunk in output.Reader.ReadAllAsync(cancellationToken))
        {
            yield return chunk;
        }
    }

    public async Task WriteAsync(string text, CancellationToken cancellationToken)
    {
        await inputLock.WaitAsync(cancellationToken);
        try
        {
            if (Volatile.Read(ref disposed) == 1 || exited.Task.IsCompleted)
            {
                throw new InvalidOperationException("The terminal has ended.");
            }

            await connection.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken);
            await connection.FlushAsync(cancellationToken);
        }
        catch (IOException exception)
        {
            throw new InvalidOperationException("The terminal no longer accepts input.", exception);
        }
        finally
        {
            inputLock.Release();
        }
    }

    public async Task ResizeAsync(TerminalSize size, CancellationToken cancellationToken)
    {
        if (exited.Task.IsCompleted)
        {
            throw new InvalidOperationException("The terminal has ended.");
        }

        await engine.ResizeAsync(execId, size, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1)
        {
            return;
        }

        await stopping.CancelAsync();
        await connection.DisposeAsync();
        try
        {
            // Also after a normal exit: background jobs of the shell may survive it.
            await killSessionProcesses();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            logger.LogWarning(exception, "Processes of terminal exec {ExecId} could not be removed.", execId);
        }

        await Task.WhenAny(Task.WhenAll(pump, exited.Task), Task.Delay(ExitWait));
        exited.TrySetResult(-1);
        stopping.Dispose();
    }

    private async Task PumpAsync()
    {
        var decoder = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetDecoder();
        var bytes = new byte[8192];
        var chars = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length)];
        try
        {
            int read;
            while ((read = await connection.ReadAsync(bytes, stopping.Token)) > 0)
            {
                var count = decoder.GetChars(bytes, 0, read, chars, 0, flush: false);
                if (count > 0)
                {
                    await output.Writer.WriteAsync(
                        new ProcessOutput(ProcessStream.StandardOutput, new string(chars, 0, count)), stopping.Token);
                }
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // Disposed, or the connection was lost.
        }
        finally
        {
            output.Writer.TryComplete();
        }

        exited.TrySetResult(await ReadExitCodeAsync());
    }

    // The exec state can lag the end of its stream by a moment.
    private async Task<int> ReadExitCodeAsync()
    {
        using var timeout = new CancellationTokenSource(ExitWait);
        try
        {
            while (true)
            {
                var state = await engine.InspectAsync(execId, timeout.Token);
                if (!state.Running)
                {
                    return state.ExitCode ?? -1;
                }

                await Task.Delay(100, timeout.Token);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or ContainerRuntimeException)
        {
            return -1;
        }
    }
}
