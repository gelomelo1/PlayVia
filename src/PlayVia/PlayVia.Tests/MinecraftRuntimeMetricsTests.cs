using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Services;
using PlayVia.Application.Services.Adapters;
using PlayVia.Application.Services.Adapters.Minecraft;
using PlayVia.Domain.Enums;
using static PlayVia.Tests.ServerManagementTests;

namespace PlayVia.Tests;

// Loaded chunks and entities over RCON, RCON failures, the MOTD and the
// server.properties editor. Console outputs are verbatim from the
// itzg/minecraft-server image (Paper 26.3 and Vanilla 1.21.1), as rcon-cli
// returns them (formatting rendered as ANSI escape sequences).
public sealed class MinecraftRuntimeMetricsTests
{
    private static readonly Guid Owner = ServerLifecycleHost.Owner;

    private const string PaperChunkInfo =
        "\u001b[34mChunks in \u001b[32mminecraft:overworld\u001b[0m:\n" +
        "\u001b[0m\u001b[34mTotal: \u001b[36m22\u001b[34m Inactive: \u001b[36m1\u001b[34m Full: \u001b[36m16\u001b[34m Block Ticking: \u001b[36m5\u001b[34m Entity Ticking: \u001b[36m0\n" +
        "\u001b[0m\u001b[34mChunks in \u001b[32mminecraft:the_nether\u001b[0m:\n" +
        "\u001b[0m\u001b[34mTotal: \u001b[36m0\u001b[34m Inactive: \u001b[36m0\u001b[34m Full: \u001b[36m0\u001b[34m Block Ticking: \u001b[36m0\u001b[34m Entity Ticking: \u001b[36m0\n" +
        "\u001b[0m\u001b[34mChunks in \u001b[32mminecraft:the_end\u001b[0m:\n" +
        "\u001b[0m\u001b[34mTotal: \u001b[36m0\u001b[34m Inactive: \u001b[36m0\u001b[34m Full: \u001b[36m0\u001b[34m Block Ticking: \u001b[36m0\u001b[34m Entity Ticking: \u001b[36m0\n" +
        "\u001b[0m\u001b[34mChunks in \u001b[32mall listed worlds\u001b[36m:\n" +
        "\u001b[0m\u001b[34mTotal: \u001b[36m22\u001b[34m Inactive: \u001b[36m1\u001b[34m Full: \u001b[36m16\u001b[34m Block Ticking: \u001b[36m5\u001b[34m Entity Ticking: \u001b[36m0\n" +
        "\u001b[0m\n";

    private static readonly string[] PaperFeatures =
    [
        "player-count", "player-list", "tps", "mspt", "loaded-entities", "loaded-chunks", "player-history",
        "graceful-shutdown", "game-commands", "motd"
    ];

    [Fact]
    public void ChunkAndEntityCountsAreParsedFromTheRealOutputs()
    {
        Assert.Equal(22, MinecraftConsoleParser.ParseChunkInfo(PaperChunkInfo));
        // Without the summary, the worlds' totals are added up.
        Assert.Equal(7, MinecraftConsoleParser.ParseChunkInfo("Chunks in minecraft:overworld:\nTotal: 4 Inactive: 0\nChunks in minecraft:the_end:\nTotal: 3 Inactive: 0"));
        Assert.Null(MinecraftConsoleParser.ParseChunkInfo("Unknown or incomplete command, see below for errorpaper chunkinfo<--[HERE]"));
        Assert.Null(MinecraftConsoleParser.ParseChunkInfo(""));

        Assert.Equal(16, MinecraftConsoleParser.ParseEntityCount("Test passed. Count: 16"));
        Assert.Equal(9, MinecraftConsoleParser.ParseEntityCount("Test passed, count: 9"));
        // No loaded entity at all.
        Assert.Equal(0, MinecraftConsoleParser.ParseEntityCount("Test failed"));
        Assert.Null(MinecraftConsoleParser.ParseEntityCount("Unknown or incomplete command"));

        Assert.True(MinecraftConsoleParser.IsUnknownCommand("Unknown or incomplete command. See below for error\n\u001b[0mnotacommand<--[HERE]"));
        Assert.True(MinecraftConsoleParser.IsUnknownCommand("Unknown or incomplete command, see below for errorpaper chunkinfo<--[HERE]"));
    }

    [Fact]
    public async Task LoadedChunksAreReadOverRconFromAPaperServer()
    {
        await using var server = await CreateAsync("paper", "PAPER", features: PaperFeatures);
        server.Runtime.OnExec = Console(new Dictionary<string, string>
        {
            ["paper chunkinfo"] = PaperChunkInfo,
            ["execute if entity @e"] = "Test passed. Count: 16",
            ["tick query"] = "The game is running normallyTarget tick rate: 20.0 per second.\n\u001b[0mAverage time per tick: 0.3ms (Target: 50.0ms)"
        });

        var statistics = await server.ManageAsync(service => service.GetStatisticsAsync(Owner, server.ServerId, default));
        ServerStatisticDto Statistic(string key) => statistics.Statistics.Single(item => item.Feature.Key == key);
        Assert.Equal(MetricState.Available, Statistic(FeatureKeys.LoadedChunks).State);
        Assert.Equal(22, Statistic(FeatureKeys.LoadedChunks).Value);
        Assert.Equal(16, Statistic(FeatureKeys.LoadedEntities).Value);
        Assert.Equal(0.3, Statistic(FeatureKeys.Mspt).Value);
        Assert.Contains(server.Runtime.Commands, command => command.Arguments.SequenceEqual(["rcon-cli", "--", "paper chunkinfo"]));
        Assert.Contains("requires RCON to be enabled and configured", Statistic(FeatureKeys.LoadedChunks).Feature.Requirements);
    }

    [Fact]
    public async Task RconFailuresAreExplainedAndNeverBecomeValues()
    {
        await using var server = await CreateAsync("paper", "PAPER", features: PaperFeatures);
        async Task<ServerStatisticDto> ChunksAsync(ContainerCommandResult result)
        {
            server.Runtime.OnExec = arguments => arguments[0] == "rcon-cli" ? result : null;
            var statistics = await server.ManageAsync(service => service.GetStatisticsAsync(Owner, server.ServerId, default));
            return statistics.Statistics.Single(item => item.Feature.Key == FeatureKeys.LoadedChunks);
        }

        // Verbatim rcon-cli errors of the itzg image: wrong password, closed port.
        var rejected = await ChunksAsync(new ContainerCommandResult(1, "", false,
            "2026/10/29 21:46:58 Failed to connect to RCON serverrcon: authentication failed"));
        Assert.Equal(MetricState.Unavailable, rejected.State);
        Assert.Null(rejected.Value);
        Assert.Contains("authentication failed", rejected.Message);
        Assert.Contains("requires RCON to be enabled and configured for this server", rejected.Message);

        var refused = await ChunksAsync(new ContainerCommandResult(1, "", false,
            "2026/10/29 21:46:58 Failed to connect to RCON serverdial tcp [::1]:25575: connect: connection refused"));
        Assert.Contains("not accepting connections", refused.Message);

        var timedOut = await ChunksAsync(new ContainerCommandResult(-1, "", true));
        Assert.Equal(MetricState.Unavailable, timedOut.State);
        Assert.Contains("did not answer in time", timedOut.Message);

        // A runtime without the command reports the metric as unsupported, not as zero.
        var unknown = await ChunksAsync(new ContainerCommandResult(0, "Unknown or incomplete command, see below for errorpaper chunkinfo<--[HERE]", false));
        Assert.Equal(MetricState.Unsupported, unknown.State);
        Assert.Null(unknown.Value);

        // A stopped server never reaches RCON.
        await using var stopped = await CreateAsync("paper", "PAPER", features: PaperFeatures, running: false);
        var notRunning = (await stopped.ManageAsync(service => service.GetStatisticsAsync(Owner, stopped.ServerId, default)))
            .Statistics.Single(item => item.Feature.Key == FeatureKeys.LoadedChunks);
        Assert.Equal(MetricState.NotRunning, notRunning.State);
        Assert.DoesNotContain(stopped.Runtime.Commands, command => command.Arguments[0] == "rcon-cli");
    }

    private static MinecraftRuntime Runtime(
        MinecraftDistribution distribution = MinecraftDistribution.Paper,
        string gameVersion = "latest",
        bool rcon = true,
        MinecraftPropertySource? motd = MinecraftPropertySource.File,
        bool itzg = true) =>
        new("minecraft", [], distribution, gameVersion, "itzg/minecraft-server:latest", itzg,
            rcon ? MinecraftRuntime.RconCliConsole : null, true,
            itzg ? new MinecraftLayout("/data", "/data/mods", "/data/unloaded_mods", "world", "/data/playvia_worlds", "1000:1000") : null,
            null, motd);

    [Fact]
    public void LoadedChunksAreVerifiedOnlyWhereTheRuntimeProvidesThem()
    {
        var feature = new MinecraftLoadedChunksFeature();
        Assert.Equal(FeatureVerification.Verified, feature.Evaluate(Runtime()).Verification);
        Assert.Equal(FeatureVerification.Verified, feature.Evaluate(Runtime(gameVersion: "26.3")).Verification);

        var oldPaper = feature.Evaluate(Runtime(gameVersion: "1.21.1"));
        Assert.Equal(FeatureVerification.Unsupported, oldPaper.Verification);
        Assert.Contains("Paper 26.x only", oldPaper.Reason);
        foreach (var distribution in new[] { MinecraftDistribution.Vanilla, MinecraftDistribution.Fabric, MinecraftDistribution.Forge })
        {
            Assert.Contains("only Paper servers provide", feature.Evaluate(Runtime(distribution)).Reason);
        }

        Assert.Contains("Purpur has not been verified", feature.Evaluate(Runtime(MinecraftDistribution.Purpur)).Reason);
        var noRcon = feature.Evaluate(Runtime(rcon: false));
        Assert.Equal(FeatureVerification.Unsupported, noRcon.Verification);
        Assert.Contains("requires RCON to be enabled and configured for this server", noRcon.Reason);
        Assert.Contains("RCON", new MinecraftLoadedEntitiesFeature().Evaluate(Runtime(rcon: false)).Reason);
    }

    [Fact]
    public void TheMotdIsVerifiedOnlyWhenTheImageKeepsTheFilesValue()
    {
        var feature = new MinecraftMotdFeature();
        Assert.Equal(FeatureVerification.Verified, feature.Evaluate(Runtime()).Verification);
        Assert.Contains("environment", feature.Evaluate(Runtime(motd: MinecraftPropertySource.Environment)).Reason);
        Assert.Contains("Config tab", feature.Evaluate(Runtime(motd: MinecraftPropertySource.Configurable)).Reason);
        Assert.Contains("CUSTOM_SERVER_PROPERTIES", feature.Evaluate(Runtime(motd: MinecraftPropertySource.Custom)).Reason);
        Assert.Equal(FeatureVerification.Unsupported, feature.Evaluate(Runtime(motd: null)).Verification);
        Assert.Equal(FeatureVerification.Unsupported, feature.Evaluate(Runtime(itzg: false)).Verification);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("MOTD: \"{{playvia.server-description}}\"", "Config tab")]
    [InlineData("MOTD: \"Fixed\"", "environment")]
    [InlineData("CUSTOM_SERVER_PROPERTIES: \"/data/custom.properties\"", "CUSTOM_SERVER_PROPERTIES")]
    public async Task MotdSupportIsDecidedFromThePackageAtUpload(string environment, string? rejection)
    {
        var compose = AdapterRegistryTests.Compose(extra: environment.Length == 0 ? "" : "      " + environment);
        var (result, issues) = await AdapterRegistryTests.ValidateAsync(
            AdapterRegistryTests.Configuration("vanilla", "latest", "motd"), compose);
        if (rejection is null)
        {
            Assert.Equal(FeatureVerification.Verified, Assert.Single(result!.Features).Verification);
            return;
        }

        // A declared feature that cannot be supported fails the upload with the reason.
        Assert.Null(result);
        Assert.Contains(rejection, Assert.Single(issues).Message);
    }

    [Fact]
    public void MotdValuesAreValidatedAndFormattingIsUnderstood()
    {
        var adapter = new MinecraftAdapter(TimeProvider.System);
        Assert.Equal("§6Gold§r\nSecond", adapter.ValidateMotd("§6Gold§r  \r\nSecond\n").Motd);
        Assert.Equal("motd_invalid", adapter.ValidateMotd("1\n2\n3").RejectionCode);
        Assert.Equal("motd_invalid", adapter.ValidateMotd("bell\u0007").RejectionCode);
        Assert.Equal("motd_invalid", adapter.ValidateMotd("§x").RejectionCode);
        Assert.Equal("motd_required", adapter.ValidateMotd(" ").RejectionCode);
        Assert.Equal("Gold\nSecond", adapter.DisplayText("§6Gold§r\nSecond"));
    }

    [Fact]
    public void ConsoleFailuresOfRconCliAreClassified()
    {
        var adapter = new MinecraftAdapter(TimeProvider.System);
        Assert.Contains("authentication failed", adapter.DescribeConsoleFailure(
            new ContainerCommandResult(1, "", false, "Failed to connect to RCON serverrcon: authentication failed")));
        Assert.Contains("not accepting connections", adapter.DescribeConsoleFailure(
            new ContainerCommandResult(1, "", false, "dial tcp [::1]:25575: connect: connection refused")));
        Assert.Contains("did not answer in time", adapter.DescribeConsoleFailure(
            new ContainerCommandResult(1, "", false, "read tcp 127.0.0.1:25575: i/o timeout")));
        Assert.Contains("no rcon-cli", adapter.DescribeConsoleFailure(new ContainerCommandResult(127, "", false)));
        Assert.Null(adapter.DescribeConsoleFailure(new ContainerCommandResult(1, "", false, "something else")));
    }

    [Fact]
    public void TheItzgImagesCredentialFilesAreProtected()
    {
        var adapter = new MinecraftAdapter(TimeProvider.System);
        var files = adapter.GetProtectedFiles(Runtime().Serialize());
        Assert.Equal(["/data/.rcon-cli.env", "/data/.rcon-cli.yaml", "/data/server.properties"], files.Select(file => file.ContainerPath));
        Assert.Equal(["rcon.password"], files.Single(file => file.Access == ProtectedFileAccess.RedactedProperties).RedactedKeys);
        Assert.Empty(adapter.GetProtectedFiles(Runtime(itzg: false).Serialize()));
    }

    [Fact]
    public void PropertiesAreChangedLineByLine()
    {
        const string original =
            "#Minecraft server properties\r\n# a comment\r\nmotd=Old\r\nlevel-name=world\r\nrcon.password=s3cr3t\r\n";
        Assert.Equal(
            "#Minecraft server properties\r\n# a comment\r\nmotd=\\u00A7aNew \\= value\\nline two\r\nlevel-name=world\r\nrcon.password=s3cr3t\r\n",
            PropertiesFile.Write(original, "motd", "§aNew = value\nline two"));
        Assert.Equal("§aNew = value\nline two", PropertiesFile.Read(PropertiesFile.Write(original, "motd", "§aNew = value\nline two"), "motd"));

        // A missing key is appended; nothing else changes.
        Assert.Equal("a=1\nmotd=Hi\n", PropertiesFile.Write("a=1", "motd", "Hi"));
        Assert.Equal("motd=\\ leading\n", PropertiesFile.Write("", "motd", " leading"));
        // Separators and escapes of the Java format are understood.
        Assert.Equal("A Paper server", PropertiesFile.Read("motd : A Paper server\n", "motd"));
        Assert.Equal("é", PropertiesFile.Read("motd=\\u00e9", "motd"));
        // Continuation lines are never mistaken for keys.
        Assert.Null(PropertiesFile.Read("x=a\\\nmotd=b\n", "motd"));

        var redacted = PropertiesFile.Redact(original, ["rcon.password"]);
        Assert.Contains("rcon.password=********\r\n", redacted);
        Assert.Contains("motd=Old\r\n", redacted);
        Assert.Equal(original.Replace("level-name=world", "level-name=castle"),
            PropertiesFile.Restore(redacted.Replace("level-name=world", "level-name=castle"), original, ["rcon.password"]));
        // A value the owner typed in is kept.
        Assert.Contains("rcon.password=chosen\r\n",
            PropertiesFile.Restore(redacted.Replace("********", "chosen"), original, ["rcon.password"]));
    }
}
