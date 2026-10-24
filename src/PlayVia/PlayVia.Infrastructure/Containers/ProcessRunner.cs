using System.Diagnostics;
using System.Text;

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
    Task<ProcessResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken);
}

public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(
        ProcessCommand command,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(command.FileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = command.WorkingDirectory ?? string.Empty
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

        using var process = new Process { StartInfo = startInfo };
        process.Start();
        process.StandardInput.Close();

        using var timeout = new CancellationTokenSource(command.Timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeout.Token);

        var output = ReadLimitedAsync(process.StandardOutput, command.MaxOutputBytes);
        var error = ReadLimitedAsync(process.StandardError, command.MaxOutputBytes);

        try
        {
            await process.WaitForExitAsync(linked.Token);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return new ProcessResult(-1, await output, await error, TimedOut: true);
        }

        return new ProcessResult(process.ExitCode, await output, await error, TimedOut: false);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited.
        }
    }

    // Keeps draining the stream after the limit so the child never blocks on a full pipe.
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
