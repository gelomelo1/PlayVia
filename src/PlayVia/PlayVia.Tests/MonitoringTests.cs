using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;
using PlayVia.Infrastructure.Containers;
using PlayVia.Infrastructure.Monitoring;

namespace PlayVia.Tests;

public sealed class MinecraftServerListPingMonitorTests
{
    private static readonly MinecraftServerListPingMonitor Monitor =
        new(TimeProvider.System, NullLogger<MinecraftServerListPingMonitor>.Instance);

    // A loopback server that reads the handshake and status request and then
    // answers with the given bytes (or not at all).
    private sealed class FakeStatusServer : IAsyncDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly Task serving;

        public FakeStatusServer(Func<byte[]?> response)
        {
            listener.Start();
            serving = ServeAsync(response);
        }

        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
        public byte[]? Handshake { get; private set; }

        private async Task ServeAsync(Func<byte[]?> response)
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync();
                var stream = client.GetStream();
                var buffer = new byte[1024];
                var read = 0;
                // Handshake packet plus the two-byte status request.
                while (read < 4 || read < buffer[0] + 1 + 2)
                {
                    var count = await stream.ReadAsync(buffer.AsMemory(read));
                    if (count == 0)
                    {
                        return;
                    }

                    read += count;
                }

                Handshake = buffer[..read];
                if (response() is { } bytes)
                {
                    await stream.WriteAsync(bytes);
                    await stream.FlushAsync();
                }
                else
                {
                    await Task.Delay(TimeSpan.FromSeconds(5));
                }
            }
            catch (Exception exception) when (exception is ObjectDisposedException or SocketException or IOException)
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            listener.Stop();
            await Task.WhenAny(serving, Task.Delay(1000));
        }
    }

    private static byte[] VarInt(int value)
    {
        var bytes = new List<byte>();
        var remaining = (uint)value;
        do
        {
            var current = (byte)(remaining & 0x7F);
            remaining >>= 7;
            if (remaining != 0)
            {
                current |= 0x80;
            }

            bytes.Add(current);
        }
        while (remaining != 0);
        return [.. bytes];
    }

    private static byte[] StatusPacket(string json)
    {
        var text = Encoding.UTF8.GetBytes(json);
        byte[] body = [.. VarInt(0), .. VarInt(text.Length), .. text];
        return [.. VarInt(body.Length), .. body];
    }

    private static JsonElement Settings(int timeoutMs) =>
        JsonSerializer.SerializeToElement(new { timeoutMs });

    [Fact]
    public async Task ReadsPlayersVersionProtocolAndMotd()
    {
        const string json =
            """
            {"version":{"name":"1.21.1","protocol":767},
             "players":{"max":20,"online":7,"sample":[]},
             "description":{"text":"§aWelcome ","extra":[{"text":"to PlayVia"}]},
             "favicon":"data:image/png;base64,AAAA"}
            """;
        await using var server = new FakeStatusServer(() => StatusPacket(json));

        var snapshot = await Monitor.GetSnapshotAsync(new GameMonitorEndpoint("127.0.0.1", server.Port), default, default);

        Assert.Equal(MonitoringAvailability.Available, snapshot.Availability);
        Assert.Equal(7, snapshot.OnlinePlayers);
        Assert.Equal(20, snapshot.MaxPlayers);
        Assert.Equal("1.21.1", snapshot.Version);
        Assert.Equal(767, snapshot.Protocol);
        Assert.Equal("Welcome to PlayVia", snapshot.Motd);
        Assert.NotNull(snapshot.ResponseTimeMs);
        Assert.Null(snapshot.Message);

        // Handshake: packet 0x00, protocol -1, host, port, next state 1 (status).
        var handshake = server.Handshake!;
        Assert.Equal(0x00, handshake[1]);
        Assert.Equal(1, handshake[handshake[0]]);
        Assert.Equal([0x01, 0x00], handshake[^2..]);
    }

    [Fact]
    public async Task UnreachableServerIsReportedAsNotAcceptingConnections()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var snapshot = await Monitor.GetSnapshotAsync(new GameMonitorEndpoint("127.0.0.1", port), default, default);

        Assert.Equal(MonitoringAvailability.Unreachable, snapshot.Availability);
        Assert.Null(snapshot.OnlinePlayers);
        Assert.NotNull(snapshot.Message);
    }

    [Fact]
    public async Task SilentServerTimesOut()
    {
        await using var server = new FakeStatusServer(() => null);

        var snapshot = await Monitor.GetSnapshotAsync(
            new GameMonitorEndpoint("127.0.0.1", server.Port), Settings(300), default);

        Assert.Equal(MonitoringAvailability.Timeout, snapshot.Availability);
        Assert.Null(snapshot.OnlinePlayers);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1,2,3]")]
    public async Task InvalidJsonIsAnInvalidResponse(string json)
    {
        await using var server = new FakeStatusServer(() => StatusPacket(json));

        var snapshot = await Monitor.GetSnapshotAsync(new GameMonitorEndpoint("127.0.0.1", server.Port), default, default);

        Assert.Equal(MonitoringAvailability.InvalidResponse, snapshot.Availability);
    }

    [Fact]
    public async Task OversizedOrMalformedPacketsAreRejected()
    {
        await using var oversized = new FakeStatusServer(() => VarInt(10 * 1024 * 1024));
        var tooLarge = await Monitor.GetSnapshotAsync(new GameMonitorEndpoint("127.0.0.1", oversized.Port), default, default);
        Assert.Equal(MonitoringAvailability.InvalidResponse, tooLarge.Availability);

        await using var wrongPacket = new FakeStatusServer(() => [.. VarInt(2), .. VarInt(5), 0x00]);
        var wrong = await Monitor.GetSnapshotAsync(new GameMonitorEndpoint("127.0.0.1", wrongPacket.Port), default, default);
        Assert.Equal(MonitoringAvailability.InvalidResponse, wrong.Availability);

        await using var truncated = new FakeStatusServer(() => [.. VarInt(50), 0x00, 0x05]);
        var cut = await Monitor.GetSnapshotAsync(new GameMonitorEndpoint("127.0.0.1", truncated.Port), default, default);
        Assert.Equal(MonitoringAvailability.Unreachable, cut.Availability);
    }

    [Fact]
    public void IncompleteStatusReportsOnlyWhatTheServerSent()
    {
        var snapshot = MinecraftServerListPingMonitor.Parse("""{"description":"Starting"}""", 5, DateTimeOffset.UtcNow);

        Assert.Equal(MonitoringAvailability.Available, snapshot.Availability);
        Assert.Null(snapshot.OnlinePlayers);
        Assert.Null(snapshot.MaxPlayers);
        Assert.Null(snapshot.Version);
        Assert.Equal("Starting", snapshot.Motd);
        Assert.NotNull(snapshot.Message);
    }

    [Fact]
    public void ValidatesItsSettings()
    {
        Assert.Empty(Monitor.ValidateSettings(default));
        Assert.Empty(Monitor.ValidateSettings(Settings(500)));
        Assert.NotEmpty(Monitor.ValidateSettings(Settings(50)));
        Assert.NotEmpty(Monitor.ValidateSettings(JsonSerializer.SerializeToElement(new { tps = true })));
    }
}

public sealed class GameMonitorRegistryTests
{
    private static readonly GameMonitorRegistry Registry = new(
    [
        new MinecraftServerListPingMonitor(TimeProvider.System, NullLogger<MinecraftServerListPingMonitor>.Instance)
    ]);

    [Fact]
    public void ParsesSupportedConfigurationAndAbsence()
    {
        var parsed = Registry.Parse("""{"game":{"type":"minecraft-slp","service":"minecraft","port":25565}}""");
        Assert.True(parsed.IsValid);
        Assert.Equal(new ServerReadiness("minecraft", 25565), ServerReadiness.From(parsed.Configuration));

        var normalized = Registry.Parse(GameMonitorRegistry.Serialize(parsed.Configuration!));
        Assert.Equal("minecraft-slp", normalized.Configuration!.Game!.Type);

        var none = Registry.Parse(null);
        Assert.True(none.IsValid);
        Assert.Null(none.Configuration);
    }

    [Theory]
    [InlineData("""{"game":{"type":"unknown","service":"s","port":1}}""", "monitoring.game.type")]
    [InlineData("""{"game":{"type":"minecraft-slp","service":"s","port":70000}}""", "monitoring.game.port")]
    [InlineData("""{"game":{"type":"minecraft-slp","service":"bad name!","port":1}}""", "monitoring.game.service")]
    [InlineData("""{"game":{"type":"minecraft-slp","service":"s","port":1,"tps":true}}""", "monitoring.game.tps")]
    [InlineData("""{"container":{}}""", "monitoring.container")]
    [InlineData("""not json""", "monitoring")]
    public void RejectsUnsupportedOrInvalidConfiguration(string json, string property)
    {
        var parsed = Registry.Parse(json);

        Assert.False(parsed.IsValid);
        Assert.Null(parsed.Configuration);
        Assert.Contains(parsed.Issues, issue => issue.Property == property);
    }
}

public sealed class ContainerResourceUsageParsingTests
{
    [Fact]
    public void SumsDockerStatsAndLeavesUnknownValuesNull()
    {
        var usage = DockerComposeRuntime.ParseResourceUsage(
            """
            {"CPUPerc":"1.50%","MemUsage":"512MiB / 2GiB"}
            {"CPUPerc":"0.25%","MemUsage":"1.5GB / 4GB"}
            """);

        Assert.Equal(1.75, usage.CpuPercent);
        Assert.Equal(512L * 1024 * 1024 + 1_500_000_000L, usage.MemoryUsageBytes);
        Assert.Equal(2L * 1024 * 1024 * 1024 + 4_000_000_000L, usage.MemoryLimitBytes);

        var unknown = DockerComposeRuntime.ParseResourceUsage("""{"CPUPerc":"--","MemUsage":"-- / --"}""");
        Assert.Null(unknown.CpuPercent);
        Assert.Null(unknown.MemoryUsageBytes);
    }
}
