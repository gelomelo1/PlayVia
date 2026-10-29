using System.Diagnostics;
using PlayVia.Application.Interfaces;
using PlayVia.Infrastructure.Containers;

namespace PlayVia.Tests;

// Real child processes (POSIX sh): cancellation, timeouts and cleanup of the
// whole process tree, which Docker CLI calls rely on.
public sealed class ProcessRunnerTests
{
    private static readonly Dictionary<string, string> Environment = new()
    {
        ["PATH"] = System.Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin"
    };

    private static ProcessCommand Shell(string script, TimeSpan? timeout = null) =>
        new("/bin/sh", ["-c", script], null, Environment, timeout ?? TimeSpan.FromSeconds(30));

    private static bool IsRunning(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static async Task<int> ReadPidAsync(string file)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (File.Exists(file) && int.TryParse(await File.ReadAllTextAsync(file), out var pid))
            {
                return pid;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("The child did not report its process ID.");
    }

    [Fact]
    public async Task CapturesOutputAndTheExitCode()
    {
        var result = await new ProcessRunner().RunAsync(Shell("echo out; echo err >&2; exit 3"), default);

        Assert.Equal(3, result.ExitCode);
        Assert.Equal("out\n", result.StandardOutput);
        Assert.Equal("err\n", result.StandardError);
        Assert.False(result.TimedOut);
    }

    [Fact]
    public async Task ATimeoutKillsTheProcessTreeAndReturnsTheOutputReadSoFar()
    {
        var pidFile = Path.Combine(Path.GetTempPath(), "playvia-pid-" + Guid.NewGuid().ToString("N"));
        var stopwatch = Stopwatch.StartNew();

        var result = await new ProcessRunner().RunAsync(
            Shell($"echo started; sleep 60 & echo $! > {pidFile}; wait", TimeSpan.FromMilliseconds(500)),
            default);

        Assert.True(result.TimedOut);
        Assert.Equal(-1, result.ExitCode);
        Assert.Equal("started\n", result.StandardOutput);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(20));
        // The grandchild (as with docker compose and its plugins) is gone too.
        Assert.False(IsRunning(await ReadPidAsync(pidFile)));
        File.Delete(pidFile);
    }

    [Fact]
    public async Task CallerCancellationKillsTheProcessTreeAndIsNotReportedAsATimeout()
    {
        var pidFile = Path.Combine(Path.GetTempPath(), "playvia-pid-" + Guid.NewGuid().ToString("N"));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ProcessRunner().RunAsync(
            Shell($"sleep 60 & echo $! > {pidFile}; wait"), cancellation.Token));

        // The caller's own token, not an internal timeout.
        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.False(IsRunning(await ReadPidAsync(pidFile)));
        File.Delete(pidFile);
    }

    [Fact]
    public async Task AnAlreadyCancelledCallerStartsNothing()
    {
        var marker = Path.Combine(Path.GetTempPath(), "playvia-marker-" + Guid.NewGuid().ToString("N"));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ProcessRunner().RunAsync(Shell($"touch {marker}"), cancellation.Token));

        await Task.Delay(200);
        Assert.False(File.Exists(marker));
    }

    [Fact]
    public async Task OutputBeyondTheLimitIsDrainedSoTheChildNeverBlocks()
    {
        var result = await new ProcessRunner().RunAsync(
            Shell("i=0; while [ $i -lt 20000 ]; do echo 0123456789012345678901234567890123456789; i=$((i+1)); done") with
            {
                MaxOutputBytes = 1000
            },
            default);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(1000, result.StandardOutput.Length);
    }

    [Fact]
    public async Task InteractiveProcessesStreamOutputAndEndWhenTheirInputCloses()
    {
        await using var shell = new ProcessRunner().Start(Shell("while read line; do echo \"got $line\"; done; echo bye"));
        await shell.WriteAsync("hello\n", default);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var output = new List<ProcessOutput>();
        await foreach (var chunk in shell.ReadOutputAsync(timeout.Token))
        {
            output.Add(chunk);
            if (string.Concat(output.Select(item => item.Text)).Contains("got hello"))
            {
                break;
            }
        }

        Assert.Contains("got hello", string.Concat(output.Select(item => item.Text)));
        await shell.DisposeAsync();
        // Disposing closed the input, so the shell finished on its own.
        Assert.Equal(0, await shell.Exited.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task DisposingKillsAnInteractiveProcessThatIgnoresItsInput()
    {
        var shell = new ProcessRunner().Start(Shell("trap '' HUP; sleep 60"));
        await shell.DisposeAsync();

        var exitCode = await shell.Exited.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.NotEqual(0, exitCode);
        await Assert.ThrowsAsync<InvalidOperationException>(() => shell.WriteAsync("x\n", default));
    }
}
