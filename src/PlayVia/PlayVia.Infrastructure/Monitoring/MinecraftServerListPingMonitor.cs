using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;

namespace PlayVia.Infrastructure.Monitoring;

// Minecraft Java Edition Server List Ping (protocol 1.7+): handshake with next
// state "status", status request, JSON status response. SLP reports only the
// version, protocol, player counts and MOTD; it cannot provide TPS or mod
// state, so those are never returned.
public sealed partial class MinecraftServerListPingMonitor(
    TimeProvider timeProvider,
    ILogger<MinecraftServerListPingMonitor> logger) : IGameMonitor
{
    public const string MonitorType = "minecraft-slp";

    // Status responses can carry a base64 favicon; larger responses are rejected.
    private const int MaxResponseBytes = 256 * 1024;
    private const int MaxMotdLength = 256;
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(3);

    [GeneratedRegex("§.", RegexOptions.CultureInvariant)]
    private static partial Regex FormattingCodePattern();

    public string Type => MonitorType;

    public IReadOnlyList<ServerIssue> ValidateSettings(JsonElement settings)
    {
        if (settings.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return [];
        }

        var issues = new List<ServerIssue>();
        foreach (var property in settings.EnumerateObject())
        {
            if (property.Name == "timeoutMs")
            {
                if (!property.Value.TryGetInt32(out var timeout) || timeout is < 100 or > 10000)
                {
                    issues.Add(new ServerIssue(
                        "monitoring_configuration_invalid",
                        "timeoutMs must be a whole number of milliseconds between 100 and 10000.",
                        "monitoring.game.settings.timeoutMs"));
                }
            }
            else
            {
                issues.Add(new ServerIssue(
                    "monitoring_configuration_invalid",
                    "The Minecraft monitor supports only the 'timeoutMs' setting.",
                    "monitoring.game.settings"));
            }
        }

        return issues;
    }

    public async Task<GameMonitorSnapshot> GetSnapshotAsync(
        GameMonitorEndpoint endpoint,
        JsonElement settings,
        CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(Timeout(settings));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            using var client = new TcpClient { NoDelay = true };
            await client.ConnectAsync(endpoint.Host, endpoint.Port, linked.Token);
            await using var stream = client.GetStream();

            await stream.WriteAsync(Handshake(endpoint), linked.Token);
            var stopwatch = Stopwatch.StartNew();
            await stream.WriteAsync(new byte[] { 0x01, 0x00 }, linked.Token);
            var json = await ReadStatusAsync(stream, linked.Token);
            var responseTime = (int)stopwatch.ElapsedMilliseconds;

            return Parse(json, responseTime, timeProvider.GetUtcNow());
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return GameMonitorSnapshot.Unavailable(
                MonitoringAvailability.Timeout,
                "The game server did not answer the status request in time.",
                timeProvider.GetUtcNow());
        }
        catch (SocketException exception)
        {
            logger.LogDebug(exception, "Minecraft status ping to port {Port} failed.", endpoint.Port);
            return GameMonitorSnapshot.Unavailable(
                MonitoringAvailability.Unreachable,
                exception.SocketErrorCode == SocketError.ConnectionRefused
                    ? "The game server is not accepting connections yet."
                    : "The game server could not be reached.",
                timeProvider.GetUtcNow());
        }
        catch (Exception exception) when (exception is IOException or EndOfStreamException)
        {
            logger.LogDebug(exception, "Minecraft status ping to port {Port} was interrupted.", endpoint.Port);
            return GameMonitorSnapshot.Unavailable(
                MonitoringAvailability.Unreachable,
                "The game server closed the connection; it may still be starting.",
                timeProvider.GetUtcNow());
        }
        catch (InvalidDataException exception)
        {
            logger.LogDebug(exception, "Minecraft status ping to port {Port} returned an invalid response.", endpoint.Port);
            return GameMonitorSnapshot.Unavailable(
                MonitoringAvailability.InvalidResponse,
                "The game server returned an invalid status response.",
                timeProvider.GetUtcNow());
        }
    }

    // Parses the status JSON. Missing optional parts are reported as null.
    public static GameMonitorSnapshot Parse(string json, int? responseTimeMs, DateTimeOffset observedAt)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The status response is not valid JSON.", exception);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("The status response is not a JSON object.");
            }

            string? version = null;
            int? protocol = null;
            if (root.TryGetProperty("version", out var versionElement) && versionElement.ValueKind == JsonValueKind.Object)
            {
                version = versionElement.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
                    ? Clean(name.GetString()!, 64)
                    : null;
                protocol = versionElement.TryGetProperty("protocol", out var number) && number.TryGetInt32(out var value)
                    ? value
                    : null;
            }

            int? online = null;
            int? max = null;
            if (root.TryGetProperty("players", out var players) && players.ValueKind == JsonValueKind.Object)
            {
                online = NonNegative(players, "online");
                max = NonNegative(players, "max");
            }

            var motd = root.TryGetProperty("description", out var description)
                ? Clean(DescriptionText(description, depth: 0), MaxMotdLength)
                : null;

            var complete = online is not null && max is not null;
            return new GameMonitorSnapshot(
                MonitoringAvailability.Available,
                complete ? null : "The game server did not report its player counts.",
                online,
                max,
                version,
                protocol,
                string.IsNullOrWhiteSpace(motd) ? null : motd,
                responseTimeMs,
                observedAt);
        }
    }

    private static byte[] Handshake(GameMonitorEndpoint endpoint)
    {
        using var body = new MemoryStream();
        WriteVarInt(body, 0x00);
        WriteVarInt(body, -1);
        var host = Encoding.UTF8.GetBytes(endpoint.Host);
        WriteVarInt(body, host.Length);
        body.Write(host);
        Span<byte> port = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(port, (ushort)endpoint.Port);
        body.Write(port);
        WriteVarInt(body, 1);

        using var packet = new MemoryStream();
        WriteVarInt(packet, (int)body.Length);
        body.WriteTo(packet);
        return packet.ToArray();
    }

    private static async Task<string> ReadStatusAsync(Stream stream, CancellationToken cancellationToken)
    {
        var length = await ReadVarIntAsync(stream, cancellationToken);
        if (length <= 0 || length > MaxResponseBytes)
        {
            throw new InvalidDataException("The status packet length is invalid.");
        }

        var packet = new byte[length];
        await stream.ReadExactlyAsync(packet, cancellationToken);

        var offset = 0;
        if (ReadVarInt(packet, ref offset) != 0x00)
        {
            throw new InvalidDataException("The response is not a status packet.");
        }

        var textLength = ReadVarInt(packet, ref offset);
        if (textLength < 0 || textLength > packet.Length - offset)
        {
            throw new InvalidDataException("The status text length is invalid.");
        }

        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(packet, offset, textLength);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("The status text is not valid UTF-8.", exception);
        }
    }

    private static void WriteVarInt(Stream stream, int value)
    {
        var remaining = (uint)value;
        do
        {
            var current = (byte)(remaining & 0x7F);
            remaining >>= 7;
            if (remaining != 0)
            {
                current |= 0x80;
            }

            stream.WriteByte(current);
        }
        while (remaining != 0);
    }

    private static async Task<int> ReadVarIntAsync(Stream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[1];
        var result = 0;
        for (var position = 0; position < 35; position += 7)
        {
            await stream.ReadExactlyAsync(buffer, cancellationToken);
            result |= (buffer[0] & 0x7F) << position;
            if ((buffer[0] & 0x80) == 0)
            {
                return result;
            }
        }

        throw new InvalidDataException("The VarInt is too long.");
    }

    private static int ReadVarInt(byte[] buffer, ref int offset)
    {
        var result = 0;
        for (var position = 0; position < 35; position += 7)
        {
            if (offset >= buffer.Length)
            {
                throw new InvalidDataException("The packet ended inside a VarInt.");
            }

            var current = buffer[offset++];
            result |= (current & 0x7F) << position;
            if ((current & 0x80) == 0)
            {
                return result;
            }
        }

        throw new InvalidDataException("The VarInt is too long.");
    }

    // The MOTD is either a plain string or a chat component with nested "extra".
    private static string DescriptionText(JsonElement element, int depth)
    {
        if (depth > 16)
        {
            return string.Empty;
        }

        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString()!,
            JsonValueKind.Array => string.Concat(element.EnumerateArray().Select(item => DescriptionText(item, depth + 1))),
            JsonValueKind.Object =>
                (element.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String
                    ? text.GetString()
                    : string.Empty) +
                (element.TryGetProperty("extra", out var extra) ? DescriptionText(extra, depth + 1) : string.Empty),
            _ => string.Empty
        };
    }

    private static int? NonNegative(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) && number >= 0
            ? number
            : null;

    private static string Clean(string value, int maxLength)
    {
        var text = new string(FormattingCodePattern().Replace(value, string.Empty)
            .Where(character => !char.IsControl(character) || character == '\n')
            .ToArray()).Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    private static TimeSpan Timeout(JsonElement settings) =>
        settings.ValueKind == JsonValueKind.Object &&
        settings.TryGetProperty("timeoutMs", out var value) &&
        value.TryGetInt32(out var milliseconds)
            ? TimeSpan.FromMilliseconds(milliseconds)
            : DefaultTimeout;
}
