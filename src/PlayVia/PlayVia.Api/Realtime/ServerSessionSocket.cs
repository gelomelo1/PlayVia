using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PlayVia.Application.Dtos.Servers;

namespace PlayVia.Api.Realtime;

// JSON text frames over one WebSocket. Sends are serialized (a WebSocket
// allows one send at a time) and bounded by a timeout: a browser that stops
// reading cannot stall the session, it is disconnected instead.
public sealed class ServerSessionSocket(WebSocket socket, TimeSpan sendTimeout, int maxMessageBytes) : IDisposable
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly SemaphoreSlim sendLock = new(1, 1);

    public bool IsOpen => socket.State == WebSocketState.Open;

    public async Task SendAsync(ServerSessionServerMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(sendTimeout);
        await sendLock.WaitAsync(timeout.Token);
        try
        {
            await socket.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, timeout.Token);
        }
        finally
        {
            sendLock.Release();
        }
    }

    // The next client message; null when the client closed the connection.
    // Throws InvalidDataException for oversized, binary or malformed frames.
    public async Task<ServerSessionClientMessage?> ReceiveAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        using var message = new MemoryStream();
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            if (result.MessageType != WebSocketMessageType.Text)
            {
                throw new InvalidDataException("Only text messages are accepted.");
            }

            if (message.Length + result.Count > maxMessageBytes)
            {
                throw new InvalidDataException("The message is too large.");
            }

            message.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                break;
            }
        }

        try
        {
            return JsonSerializer.Deserialize<ServerSessionClientMessage>(
                       Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length), JsonOptions)
                   ?? throw new InvalidDataException("The message is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The message is not a valid session message.", exception);
        }
    }

    // Sends the close frame (once); the client's acknowledgement ends ReceiveAsync.
    public async Task CloseAsync(WebSocketCloseStatus status, string description)
    {
        using var timeout = new CancellationTokenSource(sendTimeout);
        try
        {
            await sendLock.WaitAsync(timeout.Token);
            try
            {
                if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                {
                    await socket.CloseOutputAsync(status, description, timeout.Token);
                }
            }
            finally
            {
                sendLock.Release();
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or WebSocketException)
        {
            socket.Abort();
        }
    }

    public void Dispose() => sendLock.Dispose();
}
