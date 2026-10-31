using System.Net.WebSockets;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;

namespace PlayVia.Api.Realtime;

// Connects one WebSocket to a container command line session: a shell on a
// pseudo-terminal. Input frames (keystrokes) are written to the terminal,
// resize frames change its window size, and its raw output streams back as it
// is produced. While connected, ownership and runtime access are re-checked
// periodically. A lost connection leaves the shell running for the reconnect
// grace period, and reconnecting with the session ID replays the buffered output.
public sealed class ServerTerminalSessionHandler(
    IServerTerminalService terminals,
    ServerSessionRateLimiter rateLimiter,
    ServerSessionOptions options,
    TimeProvider timeProvider,
    ILogger<ServerTerminalSessionHandler> logger)
{
    public async Task RunAsync(
        ServerSessionSocket socket,
        Guid userId,
        Guid serverId,
        Guid? sessionId,
        TerminalSize size,
        CancellationToken requestAborted)
    {
        ServerTerminalSession session;
        try
        {
            session = sessionId is { } id && await terminals.ResumeAsync(userId, serverId, id, requestAborted) is { } resumed
                ? resumed
                : await terminals.OpenAsync(userId, serverId, size, requestAborted);
        }
        catch (ServerRequestException exception)
        {
            await socket.SendAsync(Message(ServerSessionEvent.Exit) with
            {
                Code = exception.ErrorCode,
                Message = exception.Message
            }, requestAborted);
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "unavailable");
            await DrainAsync(socket, requestAborted);
            return;
        }

        ServerSessionSink sink = socket.SendAsync;
        await session.AttachAsync(sink, requestAborted);
        // When the shell ends, the session has sent Exit; close the connection.
        _ = session.Completion.ContinueWith(
            _ => socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "ended"),
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default).Unwrap();
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        var authorization = KeepAuthorizedAsync(session, userId, connection.Token);

        try
        {
            while (await socket.ReceiveAsync(requestAborted) is { } message)
            {
                switch (message.Action)
                {
                    case ServerSessionAction.Input when !string.IsNullOrEmpty(message.Data):
                        await WriteAsync(socket, session, userId, message.Data, requestAborted);
                        break;
                    case ServerSessionAction.Input:
                        break;
                    case ServerSessionAction.Resize:
                        await ResizeAsync(socket, session, userId, message, requestAborted);
                        break;
                    case ServerSessionAction.Terminate:
                        await session.TerminateAsync();
                        break;
                    default:
                        await SendErrorAsync(socket, "action_not_supported", "The container command line accepts input and resize messages only.", requestAborted);
                        break;
                }
            }
        }
        catch (InvalidDataException exception)
        {
            await SendErrorAsync(socket, "protocol_error", exception.Message, requestAborted);
            await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "protocol error");
        }
        catch (Exception exception) when (exception is OperationCanceledException or WebSocketException)
        {
            // The connection was lost; the shell waits for a reconnect.
        }
        finally
        {
            await connection.CancelAsync();
            await authorization;
            await session.DetachAsync(sink);
        }

        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "closed");
        logger.LogDebug("Terminal connection to session {SessionId} closed.", session.Id);
    }

    private async Task WriteAsync(
        ServerSessionSocket socket,
        ServerTerminalSession session,
        Guid userId,
        string data,
        CancellationToken cancellationToken)
    {
        if (data.Length > options.MaxInputCharacters)
        {
            await SendErrorAsync(socket, "input_too_long",
                $"Input may have at most {options.MaxInputCharacters} characters at a time.", cancellationToken);
            return;
        }

        if (!rateLimiter.TryAcquire($"terminal:{userId}", options.MaxTerminalInputsPerMinute, TimeSpan.FromMinutes(1)))
        {
            await SendErrorAsync(socket, "rate_limited", "Too much input was sent. Wait a moment.", cancellationToken);
            return;
        }

        try
        {
            await session.WriteAsync(data, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            await SendErrorAsync(socket, "session_ended", "The shell no longer accepts input.", cancellationToken);
        }
    }

    private async Task ResizeAsync(
        ServerSessionSocket socket,
        ServerTerminalSession session,
        Guid userId,
        ServerSessionClientMessage message,
        CancellationToken cancellationToken)
    {
        var size = new TerminalSize(message.Columns ?? 0, message.Rows ?? 0);
        if (!size.IsValid)
        {
            await SendErrorAsync(socket, "terminal_size_invalid",
                $"The terminal must have 2-{TerminalSize.MaxColumns} columns and 1-{TerminalSize.MaxRows} rows.", cancellationToken);
            return;
        }

        if (!rateLimiter.TryAcquire($"terminal:{userId}", options.MaxTerminalInputsPerMinute, TimeSpan.FromMinutes(1)))
        {
            await SendErrorAsync(socket, "rate_limited", "Too many messages were sent. Wait a moment.", cancellationToken);
            return;
        }

        try
        {
            await session.ResizeAsync(size, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            await SendErrorAsync(socket, "session_ended", "The shell has ended.", cancellationToken);
        }
        catch (ContainerRuntimeException exception)
        {
            logger.LogInformation(exception, "Terminal session {SessionId} could not be resized.", session.Id);
            await SendErrorAsync(socket, "resize_failed", "The terminal could not be resized.", cancellationToken);
        }
    }

    // Ends the session as soon as the owner loses the server or its runtime.
    private async Task KeepAuthorizedAsync(ServerTerminalSession session, Guid userId, CancellationToken cancellationToken)
    {
        try
        {
            while (!session.HasEnded)
            {
                await Task.Delay(options.TerminalAuthorizationInterval, timeProvider, cancellationToken);
                if (!await terminals.AuthorizeAsync(userId, session, cancellationToken))
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The connection closed.
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            logger.LogWarning(exception, "Re-authorizing terminal session {SessionId} failed; ending it.", session.Id);
            await session.TerminateAsync();
        }
    }

    private Task SendErrorAsync(ServerSessionSocket socket, string code, string message, CancellationToken cancellationToken) =>
        socket.IsOpen
            ? socket.SendAsync(Message(ServerSessionEvent.Error) with { Code = code, Message = message }, cancellationToken)
            : Task.CompletedTask;

    // Waits for the client's close acknowledgement after a server-side close.
    internal static async Task DrainAsync(ServerSessionSocket socket, CancellationToken cancellationToken)
    {
        try
        {
            while (await socket.ReceiveAsync(cancellationToken) is not null)
            {
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or WebSocketException or InvalidDataException)
        {
        }
    }

    private ServerSessionServerMessage Message(ServerSessionEvent kind) => new(kind, timeProvider.GetUtcNow());
}
