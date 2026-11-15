using PlayVia.Application.Services;

namespace PlayVia.Application.Interfaces;

// The container command line of a server: a shell attached to a
// pseudo-terminal inside the server's main container, opened for its owner
// only. It is a capability of the hosting runtime and does not depend on the
// game adapter.
public interface IServerTerminalService
{
    // Throws ServerRequestException when the server is missing or not owned,
    // the runtime cannot provide a terminal, or session limits are reached.
    Task<ServerTerminalSession> OpenAsync(
        Guid ownerUserId,
        Guid serverId,
        TerminalSize size,
        CancellationToken cancellationToken);

    // Re-checks ownership and runtime access of a running session and ends it
    // when either is gone. Returns whether the session may continue.
    Task<bool> AuthorizeAsync(Guid ownerUserId, ServerTerminalSession session, CancellationToken cancellationToken);

    // The owner's still-running session of this server, or null.
    Task<ServerTerminalSession?> ResumeAsync(
        Guid ownerUserId,
        Guid serverId,
        Guid sessionId,
        CancellationToken cancellationToken);
}

// The game server console: game commands through the adapter (never a shell)
// and, when the server log is a verified feature, the live log.
public interface IServerConsoleService
{
    // Requires the game console feature. Throws ServerRequestException.
    Task<ServerConsoleConnection> OpenAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);

    // One command, rate limited per user; re-authorized on every call.
    Task<Dtos.Servers.ConsoleCommandResultDto> ExecuteAsync(
        Guid ownerUserId,
        Guid serverId,
        string command,
        CancellationToken cancellationToken);
}

// LogStream is null when the log is not streamed; the caller disposes it.
// RemoveFormatting removes the game's formatting codes from log lines.
public sealed record ServerConsoleConnection(
    IInteractiveProcess? LogStream,
    string? LogUnavailableReason,
    Func<string, string>? RemoveFormatting = null);
