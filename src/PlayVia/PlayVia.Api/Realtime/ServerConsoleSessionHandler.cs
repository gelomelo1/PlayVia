using System.Net.WebSockets;
using System.Text;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;

namespace PlayVia.Api.Realtime;

// Connects one WebSocket to the game server console. Each command frame is
// validated and run through the adapter (re-authorized every time) and its
// response is sent back as a Result frame; when the server log is a verified
// feature, new log lines stream as Log frames while the connection is open.
public sealed class ServerConsoleSessionHandler(
    IServerConsoleService console,
    ServerSessionOptions options,
    TimeProvider timeProvider,
    ILogger<ServerConsoleSessionHandler> logger)
{
    private const int MaxLogLineCharacters = 2000;

    public async Task RunAsync(
        ServerSessionSocket socket,
        Guid userId,
        Guid serverId,
        CancellationToken requestAborted)
    {
        ServerConsoleConnection connection;
        try
        {
            connection = await console.OpenAsync(userId, serverId, requestAborted);
        }
        catch (ServerRequestException exception)
        {
            await socket.SendAsync(Message(ServerSessionEvent.Exit) with
            {
                Code = exception.ErrorCode,
                Message = exception.Message
            }, requestAborted);
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "unavailable");
            await ServerTerminalSessionHandler.DrainAsync(socket, requestAborted);
            return;
        }

        await using var logs = connection.LogStream;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        await socket.SendAsync(Message(ServerSessionEvent.Ready) with
        {
            LogStreaming = logs is not null,
            Message = connection.LogUnavailableReason
        }, requestAborted);

        var logPump = logs is null ? Task.CompletedTask : PumpLogsAsync(socket, logs, connection.RemoveFormatting, lifetime.Token);
        // The maximum duration ends the session with an explanation instead of
        // aborting the connection mid-frame.
        var expiry = EndAfterAsync(socket, options.ConsoleMaxDuration, lifetime.Token);

        try
        {
            while (await socket.ReceiveAsync(requestAborted) is { } message)
            {
                switch (message.Action)
                {
                    case ServerSessionAction.Command:
                        await RunCommandAsync(socket, userId, serverId, message, requestAborted);
                        break;
                    case ServerSessionAction.Terminate:
                        await socket.SendAsync(Message(ServerSessionEvent.Exit) with
                        {
                            Code = "terminated",
                            Message = "The console session was ended."
                        }, requestAborted);
                        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "terminated");
                        break;
                    default:
                        await SendAsync(socket, Message(ServerSessionEvent.Error) with
                        {
                            Code = "action_not_supported",
                            Message = "The game server console accepts commands only."
                        }, requestAborted);
                        break;
                }
            }
        }
        catch (InvalidDataException exception)
        {
            await SendAsync(socket, Message(ServerSessionEvent.Error) with { Code = "protocol_error", Message = exception.Message }, requestAborted);
            await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "protocol error");
        }
        catch (Exception exception) when (exception is OperationCanceledException or WebSocketException)
        {
            // The connection was lost.
        }
        finally
        {
            await lifetime.CancelAsync();
            await Task.WhenAll(logPump, expiry);
        }

        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "closed");
    }

    private async Task RunCommandAsync(
        ServerSessionSocket socket,
        Guid userId,
        Guid serverId,
        ServerSessionClientMessage message,
        CancellationToken cancellationToken)
    {
        var command = message.Command ?? string.Empty;
        try
        {
            var result = await console.ExecuteAsync(userId, serverId, command, cancellationToken);
            await SendAsync(socket, Message(ServerSessionEvent.Result) with
            {
                CommandId = message.CommandId,
                Command = result.Command,
                Data = result.Output,
                Truncated = result.Truncated
            }, cancellationToken);
        }
        catch (ServerRequestException exception)
        {
            await SendAsync(socket, Message(ServerSessionEvent.Error) with
            {
                CommandId = message.CommandId,
                Command = command.Length <= 256 ? command : command[..256],
                Code = exception.ErrorCode,
                Message = exception.Message
            }, cancellationToken);
        }
    }

    private async Task PumpLogsAsync(
        ServerSessionSocket socket,
        IInteractiveProcess logs,
        Func<string, string>? removeFormatting,
        CancellationToken cancellationToken)
    {
        var pending = new StringBuilder();
        try
        {
            await foreach (var chunk in logs.ReadOutputAsync(cancellationToken))
            {
                pending.Append(chunk.Text);
                int newline;
                while ((newline = IndexOf(pending, '\n')) >= 0 || pending.Length > MaxLogLineCharacters)
                {
                    var length = newline >= 0 ? newline : MaxLogLineCharacters;
                    var line = pending.ToString(0, length);
                    pending.Remove(0, newline >= 0 ? newline + 1 : length);
                    var clean = ConsoleOutputSanitizer.Sanitize(line, MaxLogLineCharacters, removeFormatting);
                    if (clean.Length > 0)
                    {
                        await socket.SendAsync(Message(ServerSessionEvent.Log) with { Data = clean }, cancellationToken);
                    }
                }
            }

            await SendAsync(socket, Message(ServerSessionEvent.Error) with
            {
                Code = "log_stream_ended",
                Message = "The server log stream ended. The server may have stopped."
            }, cancellationToken);
        }
        catch (Exception exception) when (exception is OperationCanceledException or WebSocketException or InvalidOperationException)
        {
            // The session ended or the connection was lost.
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Streaming a server log failed.");
        }
    }

    private async Task EndAfterAsync(ServerSessionSocket socket, TimeSpan duration, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(duration, timeProvider, cancellationToken);
            await socket.SendAsync(Message(ServerSessionEvent.Exit) with
            {
                Code = "max_duration",
                Message = $"The console session reached its maximum duration of {duration.TotalMinutes:0} minutes. Reconnect to continue."
            }, CancellationToken.None);
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "max duration");
        }
        catch (Exception exception) when (exception is OperationCanceledException or WebSocketException)
        {
        }
    }

    private static async Task SendAsync(ServerSessionSocket socket, ServerSessionServerMessage message, CancellationToken cancellationToken)
    {
        if (socket.IsOpen)
        {
            await socket.SendAsync(message, cancellationToken);
        }
    }

    private static int IndexOf(StringBuilder builder, char value)
    {
        for (var index = 0; index < builder.Length; index++)
        {
            if (builder[index] == value)
            {
                return index;
            }
        }

        return -1;
    }

    private ServerSessionServerMessage Message(ServerSessionEvent kind) => new(kind, timeProvider.GetUtcNow());
}
