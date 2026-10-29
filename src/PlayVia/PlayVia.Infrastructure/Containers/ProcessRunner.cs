using System.Diagnostics;
using System.Text;
using PlayVia.Application.Interfaces;

namespace PlayVia.Infrastructure.Containers;

public sealed record ProcessCommand(
    string FileName,
    IReadOnlyList<string> Arguments,
    string? WorkingDirectory,
    IReadOnlyDictionary<string, string> Environment,
    TimeSpan Timeout,
    int MaxOutputBytes = 1024 * 1024);

public sealed record ProcessResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut);

// Runs an external program with an explicit argument list (never a shell
// string) and a fully specified environment.
public interface IProcessRunner
{
    // Throws Win32Exception when the executable cannot be started.
    //
    // The process gets command.Timeout. When it expires, the process tree is
    // killed and a result with TimedOut = true (and the output read so far) is
    // returned. When cancellationToken is cancelled, the process tree is killed
    // as well, and OperationCanceledException for that token is thrown. In both
    // cases the process has exited (or the kill was abandoned after
    // ProcessRunner.KillWaitTimeout) before the method returns, so no CLI
    // process outlives the call.
    Task<ProcessResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken);

    // Starts a long-running process whose input and output are streamed (an
    // interactive shell or a log follower). The caller owns the result.
    IInteractiveProcess Start(ProcessCommand command);
}

public sealed class ProcessRunner : IProcessRunner
{
    // How long a killed process tree may take to exit and close its pipes.
    public static readonly TimeSpan KillWaitTimeout = TimeSpan.FromSeconds(5);

    public async Task<ProcessResult> RunAsync(
        ProcessCommand command,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var process = new Process { StartInfo = CreateStartInfo(command) };
        process.Start();
        process.StandardInput.Close();

        // Readers keep draining after the limit, so the child never blocks on a full pipe.
        var output = ReadLimitedAsync(process.StandardOutput, command.MaxOutputBytes);
        var error = ReadLimitedAsync(process.StandardError, command.MaxOutputBytes);

        using var timeout = new CancellationTokenSource(command.Timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            await process.WaitForExitAsync(linked.Token);
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            // Either the caller gave up or the process overran its timeout. In
            // both cases it must not keep running: kill the tree and wait until
            // it is gone, without the (already cancelled) caller token.
            await KillAndWaitAsync(process);
            var partialOutput = await CompletedOrEmptyAsync(output);
            var partialError = await CompletedOrEmptyAsync(error);
            cancellationToken.ThrowIfCancellationRequested();
            return new ProcessResult(-1, partialOutput, partialError, TimedOut: true);
        }

        // WaitForExitAsync also waits for the redirected streams to reach EOF.
        return new ProcessResult(process.ExitCode, await output, await error, TimedOut: false);
    }

    public IInteractiveProcess Start(ProcessCommand command)
    {
        var process = new Process { StartInfo = CreateStartInfo(command), EnableRaisingEvents = true };
        process.Start();
        return new InteractiveProcess(process, command.MaxOutputBytes);
    }

    internal static async Task KillAndWaitAsync(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited.
        }

        using var wait = new CancellationTokenSource(KillWaitTimeout);
        try
        {
            await process.WaitForExitAsync(wait.Token);
        }
        catch (OperationCanceledException)
        {
            // The kill was delivered; a process stuck in the kernel is abandoned
            // rather than blocking the caller forever.
        }
    }

    private static ProcessStartInfo CreateStartInfo(ProcessCommand command)
    {
        var startInfo = new ProcessStartInfo(command.FileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = command.WorkingDirectory ?? string.Empty,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var argument in command.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment.Clear();
        foreach (var (name, value) in command.Environment)
        {
            startInfo.Environment[name] = value;
        }

        return startInfo;
    }

    // A killed tree closes its pipes; a grandchild that inherited them and
    // survived must not keep the caller waiting.
    private static async Task<string> CompletedOrEmptyAsync(Task<string> reader)
    {
        var completed = await Task.WhenAny(reader, Task.Delay(KillWaitTimeout));
        return completed == reader ? await reader : string.Empty;
    }

    private static async Task<string> ReadLimitedAsync(StreamReader reader, int maxBytes)
    {
        var builder = new StringBuilder();
        var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
        {
            if (builder.Length < maxBytes)
            {
                builder.Append(buffer, 0, Math.Min(read, maxBytes - builder.Length));
            }
        }

        return builder.ToString();
    }
}
