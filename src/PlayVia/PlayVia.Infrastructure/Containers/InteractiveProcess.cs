using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using PlayVia.Application.Interfaces;

namespace PlayVia.Infrastructure.Containers;

// A started process whose output is pumped into a bounded channel. A slow
// consumer blocks the readers, which blocks the child on its full pipe, so
// memory stays bounded without dropping output.
public sealed class InteractiveProcess : IInteractiveProcess
{
    private static readonly TimeSpan InputCloseGracePeriod = TimeSpan.FromSeconds(2);

    private readonly Process process;
    private readonly Channel<ProcessOutput> output = Channel.CreateBounded<ProcessOutput>(
        new BoundedChannelOptions(64) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly SemaphoreSlim inputLock = new(1, 1);
    private readonly CancellationTokenSource stopping = new();
    private readonly Task pump;
    private int disposed;

    internal InteractiveProcess(Process process, int maxChunkCharacters)
    {
        this.process = process;
        Exited = WaitForExitCodeAsync();
        pump = PumpAsync(Math.Clamp(maxChunkCharacters, 256, 16 * 1024));
    }

    public Task<int> Exited { get; }

    public async IAsyncEnumerable<ProcessOutput> ReadOutputAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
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
            if (Volatile.Read(ref disposed) == 1 || Exited.IsCompleted)
            {
                throw new InvalidOperationException("The process has exited.");
            }

            await process.StandardInput.WriteAsync(text.AsMemory(), cancellationToken);
            await process.StandardInput.FlushAsync(cancellationToken);
        }
        catch (IOException exception)
        {
            throw new InvalidOperationException("The process no longer accepts input.", exception);
        }
        finally
        {
            inputLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1)
        {
            return;
        }

        if (!Exited.IsCompleted)
        {
            // A writer blocked on a full pipe must not keep the input open.
            var locked = await inputLock.WaitAsync(InputCloseGracePeriod);
            try
            {
                process.StandardInput.Close();
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                // The process is already gone.
            }
            finally
            {
                if (locked)
                {
                    inputLock.Release();
                }
            }

            if (await Task.WhenAny(Exited, Task.Delay(InputCloseGracePeriod)) != Exited)
            {
                await ProcessRunner.KillAndWaitAsync(process);
            }
        }

        // Unblocks readers waiting on a full channel nobody consumes anymore.
        await stopping.CancelAsync();
        await Task.WhenAny(Task.WhenAll(pump, Exited), Task.Delay(ProcessRunner.KillWaitTimeout));
        process.Dispose();
        stopping.Dispose();
    }

    private async Task<int> WaitForExitCodeAsync()
    {
        await process.WaitForExitAsync();
        try
        {
            return process.ExitCode;
        }
        catch (InvalidOperationException)
        {
            // Disposed after a kill that did not complete in time.
            return -1;
        }
    }

    private async Task PumpAsync(int chunkCharacters)
    {
        try
        {
            await Task.WhenAll(
                ReadAsync(process.StandardOutput, ProcessStream.StandardOutput, chunkCharacters),
                ReadAsync(process.StandardError, ProcessStream.StandardError, chunkCharacters));
        }
        finally
        {
            output.Writer.TryComplete();
        }
    }

    private async Task ReadAsync(StreamReader reader, ProcessStream stream, int chunkCharacters)
    {
        var buffer = new char[chunkCharacters];
        try
        {
            int read;
            while ((read = await reader.ReadAsync(buffer.AsMemory(), stopping.Token)) > 0)
            {
                await output.Writer.WriteAsync(new ProcessOutput(stream, new string(buffer, 0, read)), stopping.Token);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or IOException)
        {
            // Stopped while disposing.
        }
    }
}
