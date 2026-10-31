using System.Text;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

// A sink receives a session's messages in order; it applies its own send
// timeout and throws when the connection is gone.
public delegate Task ServerSessionSink(ServerSessionServerMessage message, CancellationToken cancellationToken);

// One running shell attached to a pseudo-terminal in a server's container.
// Output is the raw terminal stream (control sequences included) for a
// terminal emulator in the browser. The shell outlives a single connection:
// after a disconnect it keeps running for the reconnect grace period, and a
// reconnecting browser gets the buffered output replayed. It ends on exit,
// explicit termination, idle timeout, maximum duration, an expired grace
// period or lost authorization; ending removes the shell and its processes.
public sealed class ServerTerminalSession
{
    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan GateTimeout = TimeSpan.FromSeconds(10);

    // Exit codes of a shell that could not be started (126: not executable, 127: not found).
    private static readonly int[] ShellUnavailableExitCodes = [126, 127];
    private static readonly TimeSpan ShellStartWindow = TimeSpan.FromSeconds(5);

    private readonly ITerminalProcess process;
    private readonly ServerSessionOptions options;
    private readonly TimeProvider timeProvider;
    private readonly ILogger logger;
    private readonly Action<ServerTerminalSession> onEnded;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly StringBuilder replay = new();
    private readonly CancellationTokenSource ended = new();
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ServerSessionSink? sink;
    private DateTimeOffset lastInputAt;
    private DateTimeOffset? detachedAt;
    private int ending;

    internal ServerTerminalSession(
        Guid ownerUserId,
        Guid serverId,
        string service,
        ITerminalProcess process,
        ServerSessionOptions options,
        TimeProvider timeProvider,
        ILogger logger,
        Action<ServerTerminalSession> onEnded)
    {
        OwnerUserId = ownerUserId;
        ServerId = serverId;
        Service = service;
        this.process = process;
        this.options = options;
        this.timeProvider = timeProvider;
        this.logger = logger;
        this.onEnded = onEnded;
        StartedAt = lastInputAt = timeProvider.GetUtcNow();
        detachedAt = StartedAt;
    }

    public Guid Id { get; } = Guid.CreateVersion7();
    public Guid OwnerUserId { get; }
    public Guid ServerId { get; }
    public string Service { get; }
    public DateTimeOffset StartedAt { get; }

    // Completes once the session has ended and its shell is gone.
    public Task Completion => completion.Task;

    public bool HasEnded => Volatile.Read(ref ending) == 1;

    internal void Start()
    {
        _ = PumpAsync();
        _ = WatchAsync();
    }

    // Makes the sink the session's only receiver: it gets Ready, the buffered
    // output, and then everything new. A previous connection is replaced.
    public async Task AttachAsync(ServerSessionSink receiver, CancellationToken cancellationToken)
    {
        if (!await gate.WaitAsync(GateTimeout, cancellationToken))
        {
            throw new InvalidOperationException("The session is busy.");
        }

        try
        {
            if (HasEnded)
            {
                throw new InvalidOperationException("The session has ended.");
            }

            sink = receiver;
            detachedAt = null;
            await receiver(Message(ServerSessionEvent.Ready) with { SessionId = Id.ToString(), Service = Service }, cancellationToken);
            if (replay.Length > 0)
            {
                await receiver(Message(ServerSessionEvent.Output) with
                {
                    Data = replay.ToString(),
                    Stream = ServerSessionStream.StandardOutput
                }, cancellationToken);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    // Called when the connection of this sink closes; the shell keeps running.
    public async Task DetachAsync(ServerSessionSink receiver)
    {
        if (!await gate.WaitAsync(GateTimeout))
        {
            return;
        }

        try
        {
            if (ReferenceEquals(sink, receiver))
            {
                sink = null;
                detachedAt = timeProvider.GetUtcNow();
            }
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task WriteAsync(string input, CancellationToken cancellationToken)
    {
        if (HasEnded)
        {
            throw new InvalidOperationException("The session has ended.");
        }

        lastInputAt = timeProvider.GetUtcNow();
        await process.WriteAsync(input, cancellationToken);
    }

    public async Task ResizeAsync(TerminalSize size, CancellationToken cancellationToken)
    {
        if (HasEnded)
        {
            throw new InvalidOperationException("The session has ended.");
        }

        if (!size.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(size), "The terminal size is invalid.");
        }

        await process.ResizeAsync(size, cancellationToken);
    }

    public Task TerminateAsync() => EndAsync("terminated", "The session was ended.");

    private async Task PumpAsync()
    {
        try
        {
            // Raw terminal output: the browser's terminal emulator interprets
            // control sequences; JSON framing keeps them inert as data.
            await foreach (var chunk in process.ReadOutputAsync(ended.Token))
            {
                var text = chunk.Text;
                if (text.Length == 0)
                {
                    continue;
                }

                await gate.WaitAsync(ended.Token);
                try
                {
                    Remember(text);
                    if (sink is { } receiver)
                    {
                        try
                        {
                            await receiver(Message(ServerSessionEvent.Output) with
                            {
                                Data = text,
                                Stream = chunk.Stream == ProcessStream.StandardError
                                    ? ServerSessionStream.StandardError
                                    : ServerSessionStream.StandardOutput
                            }, CancellationToken.None);
                        }
                        catch (Exception exception) when (exception is not OperationCanceledException || !ended.IsCancellationRequested)
                        {
                            // The connection is gone; keep the shell for a reconnect.
                            sink = null;
                            detachedAt = timeProvider.GetUtcNow();
                        }
                    }
                }
                finally
                {
                    gate.Release();
                }
            }

            var exitCode = await process.Exited;
            if (ShellUnavailableExitCodes.Contains(exitCode) && timeProvider.GetUtcNow() - StartedAt < ShellStartWindow)
            {
                await EndAsync("shell_unavailable",
                    $"The shell could not be started (exit code {exitCode}). This container image may not include " +
                    $"{options.TerminalShell[0]} or the programs it needs, so no terminal is available for it.", exitCode);
                return;
            }

            await EndAsync("exited", $"The shell exited with code {exitCode}.", exitCode);
        }
        catch (OperationCanceledException) when (ended.IsCancellationRequested)
        {
            // Ended elsewhere.
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Terminal session {SessionId} of server {ServerId} failed.", Id, ServerId);
            await EndAsync("failed", "The session failed.");
        }
    }

    private async Task WatchAsync()
    {
        try
        {
            while (!ended.IsCancellationRequested)
            {
                await Task.Delay(WatchInterval, timeProvider, ended.Token);
                var now = timeProvider.GetUtcNow();
                if (now - StartedAt >= options.TerminalMaxDuration)
                {
                    await EndAsync("max_duration",
                        $"The session reached its maximum duration of {options.TerminalMaxDuration.TotalMinutes:0} minutes.");
                }
                else if (now - lastInputAt >= options.TerminalIdleTimeout)
                {
                    await EndAsync("idle",
                        $"The session ended after {options.TerminalIdleTimeout.TotalMinutes:0} minutes without input.");
                }
                else if (detachedAt is { } since && now - since >= options.TerminalReconnectGracePeriod)
                {
                    await EndAsync("disconnected", "The session ended because the browser did not reconnect.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Ended.
        }
    }

    internal async Task EndAsync(string code, string message, int? exitCode = null)
    {
        if (Interlocked.Exchange(ref ending, 1) == 1)
        {
            return;
        }

        await ended.CancelAsync();
        try
        {
            if (await gate.WaitAsync(GateTimeout))
            {
                try
                {
                    if (sink is { } receiver)
                    {
                        await receiver(Message(ServerSessionEvent.Exit) with
                        {
                            Code = code,
                            Message = message,
                            ExitCode = exitCode
                        }, CancellationToken.None);
                    }
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    // The connection is already gone.
                }
                finally
                {
                    sink = null;
                    gate.Release();
                }
            }

            await process.DisposeAsync();
            logger.LogInformation(
                "Terminal session {SessionId} of server {ServerId} ended ({Reason}).", Id, ServerId, code);
        }
        finally
        {
            onEnded(this);
            completion.TrySetResult();
        }
    }

    // Keeps the newest output only, so a reconnect replays a bounded tail.
    private void Remember(string text)
    {
        replay.Append(text);
        var excess = replay.Length - options.TerminalReplayCharacters;
        if (excess > 0)
        {
            replay.Remove(0, excess);
        }
    }

    private ServerSessionServerMessage Message(ServerSessionEvent kind) => new(kind, timeProvider.GetUtcNow());
}

// The running terminal sessions of this API process, with per-user and
// per-server limits. Sessions are in memory: they end with the process.
public sealed class ServerTerminalSessions(ServerSessionOptions options)
{
    private readonly Lock sync = new();
    private readonly Dictionary<Guid, ServerTerminalSession> sessions = [];
    private readonly List<(Guid OwnerUserId, Guid ServerId)> reservations = [];

    // Reserves a slot before the shell starts, so concurrent requests cannot exceed the limits.
    public IDisposable? TryReserve(Guid ownerUserId, Guid serverId, out string? rejection)
    {
        lock (sync)
        {
            var active = sessions.Values.Select(item => (item.OwnerUserId, item.ServerId)).Concat(reservations).ToArray();
            if (active.Count(item => item.OwnerUserId == ownerUserId) >= options.MaxTerminalSessionsPerUser)
            {
                rejection = $"You already have {options.MaxTerminalSessionsPerUser} open terminal sessions. Close one first.";
                return null;
            }

            if (active.Count(item => item.ServerId == serverId) >= options.MaxTerminalSessionsPerServer)
            {
                rejection = $"This server already has {options.MaxTerminalSessionsPerServer} open terminal sessions. Close one first.";
                return null;
            }

            reservations.Add((ownerUserId, serverId));
            rejection = null;
            return new Reservation(this, ownerUserId, serverId);
        }
    }

    internal ServerTerminalSession Create(
        IDisposable reservation,
        Guid ownerUserId,
        Guid serverId,
        string service,
        ITerminalProcess process,
        TimeProvider timeProvider,
        ILogger logger)
    {
        var session = new ServerTerminalSession(
            ownerUserId, serverId, service, process, options, timeProvider, logger, Remove);
        lock (sync)
        {
            sessions[session.Id] = session;
            reservation.Dispose();
        }

        session.Start();
        return session;
    }

    public ServerTerminalSession? Find(Guid ownerUserId, Guid serverId, Guid sessionId)
    {
        lock (sync)
        {
            return sessions.TryGetValue(sessionId, out var session) &&
                   session.OwnerUserId == ownerUserId && session.ServerId == serverId && !session.HasEnded
                ? session
                : null;
        }
    }

    public int Count
    {
        get
        {
            lock (sync)
            {
                return sessions.Count;
            }
        }
    }

    private void Remove(ServerTerminalSession session)
    {
        lock (sync)
        {
            sessions.Remove(session.Id);
        }
    }

    private sealed class Reservation(ServerTerminalSessions owner, Guid ownerUserId, Guid serverId) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
            {
                lock (owner.sync)
                {
                    owner.reservations.Remove((ownerUserId, serverId));
                }
            }
        }
    }
}

// Fixed-window limits for session input, per key (for example a user).
public sealed class ServerSessionRateLimiter(TimeProvider timeProvider)
{
    private readonly Lock sync = new();
    private readonly Dictionary<string, (DateTimeOffset WindowStart, int Count)> windows = [];

    public bool TryAcquire(string key, int limit, TimeSpan window)
    {
        var now = timeProvider.GetUtcNow();
        lock (sync)
        {
            if (windows.Count > 10_000)
            {
                foreach (var stale in windows.Where(item => now - item.Value.WindowStart >= window).Select(item => item.Key).ToArray())
                {
                    windows.Remove(stale);
                }
            }

            var current = windows.GetValueOrDefault(key);
            if (now - current.WindowStart >= window)
            {
                current = (now, 0);
            }

            if (current.Count >= limit)
            {
                windows[key] = current;
                return false;
            }

            windows[key] = (current.WindowStart, current.Count + 1);
            return true;
        }
    }
}
