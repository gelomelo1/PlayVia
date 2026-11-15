using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services.Adapters;
using PlayVia.Application.Services.Adapters.Minecraft;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Tests;

public sealed class AdapterRegistryTests
{
    public const string MinecraftMonitoring = """{"game":{"type":"minecraft-slp","service":"minecraft","port":25565}}""";

    public static string Compose(string type = "VANILLA", string version = "LATEST", string image = "itzg/minecraft-server:latest", string extra = "") =>
        $$$"""
        services:
          minecraft:
            image: {{{image}}}
            ports:
              - "25565:25565"
            environment:
              EULA: "TRUE"
              TYPE: "{{{type}}}"
              VERSION: "{{{version}}}"
              SERVER_NAME: "{{playvia.server-name}}"
              MAX_PLAYERS: "{{playvia.max-players}}"
        {{{extra}}}
            volumes:
              - data:/data
        volumes:
          data:
        """;

    public static string Configuration(string distribution, string gameVersion, params string[] features) =>
        JsonSerializer.Serialize(new
        {
            adapter = "minecraft",
            service = "minecraft",
            runtime = new { distribution, gameVersion },
            features
        });

    internal static async Task<(VerifiedAdapterConfiguration? Result, IReadOnlyList<Application.Dtos.VersionUploads.UploadIssue> Issues)> ValidateAsync(
        string configuration,
        string compose,
        string? monitoring = MinecraftMonitoring,
        string game = "igdb:121")
    {
        await using var host = UploadPipelineHost.Create();
        await using var scope = host.CreateScope();
        var parsed = scope.ServiceProvider.GetRequiredService<IGameMonitorRegistry>().Parse(monitoring).Configuration;
        return await scope.ServiceProvider.GetRequiredService<AdapterConfigurationValidator>()
            .ValidateAsync(configuration, game, compose, parsed, default);
    }

    [Fact]
    public async Task RegistryRowsAreSeededAndMatchTheCodeImplementation()
    {
        await using var host = UploadPipelineHost.Create();
        await using var scope = host.CreateScope();
        var adapters = await scope.ServiceProvider.GetRequiredService<IAdapterRegistryRepository>().GetAdaptersAsync(default);

        var minecraft = Assert.Single(adapters);
        Assert.Equal("minecraft", minecraft.Key);
        Assert.Equal(RegistryStatus.Available, minecraft.Status);
        Assert.Equal(["igdb:121"], minecraft.SupportedGames);

        // Every implementation is registered. Registered features the game
        // cannot support stay registered without an implementation, so the UI
        // can show them as unsupported instead of hiding them.
        var code = scope.ServiceProvider.GetRequiredService<IGameAdapterRegistry>().Find("minecraft")!;
        var registered = minecraft.Features.Select(feature => feature.Key).ToArray();
        Assert.Empty(code.ImplementedFeatures.Except(registered));
        Assert.Equal(
            [FeatureKeys.ServerPassword, FeatureKeys.MaxPlayers],
            registered.Except(code.ImplementedFeatures).ToArray());

        // The container command line is a runtime capability, not an adapter feature.
        Assert.DoesNotContain("container-cli", registered);

        // Loaded chunks have a verified data source (Paper); its requirements say so, including RCON.
        var chunks = minecraft.Features.Single(item => item.Key == FeatureKeys.LoadedChunks);
        Assert.Equal(RegistryStatus.Available, chunks.Status);
        Assert.Contains("requires RCON to be enabled and configured for this server", chunks.Requirements);
        Assert.Contains("Paper", chunks.Requirements);
        Assert.Contains("requires RCON to be enabled and configured for this server",
            minecraft.Features.Single(item => item.Key == FeatureKeys.LoadedEntities).Requirements);
        Assert.Equal("ms", minecraft.Features.Single(item => item.Key == FeatureKeys.Mspt).Unit);
    }

    [Fact]
    public async Task RegistryOrderAndKindsAreStableReferenceData()
    {
        await using var host = UploadPipelineHost.Create();
        await using var scope = host.CreateScope();
        var minecraft = (await scope.ServiceProvider.GetRequiredService<IAdapterRegistryRepository>().GetAdaptersAsync(default)).Single();

        // The repository returns the registry order, which is unique and never depends on support.
        Assert.Equal(minecraft.Features.OrderBy(item => item.DisplayOrder).Select(item => item.Key), minecraft.Features.Select(item => item.Key));
        Assert.Equal(minecraft.Features.Count, minecraft.Features.Select(item => item.DisplayOrder).Distinct().Count());

        string[] Kind(FeatureKind kind) => minecraft.Features.Where(item => item.Kind == kind).Select(item => item.Key).ToArray();
        Assert.Equal(
            [FeatureKeys.PlayerCount, FeatureKeys.PlayerList, FeatureKeys.Tps, FeatureKeys.Mspt,
             FeatureKeys.LoadedEntities, FeatureKeys.LoadedChunks, FeatureKeys.PlayerHistory],
            Kind(FeatureKind.Query));
        Assert.Equal([FeatureKeys.GameCommands], Kind(FeatureKind.Console));
        Assert.Equal(
            [FeatureKeys.PlayerKick, FeatureKeys.ServerPassword, FeatureKeys.Whitelist, FeatureKeys.Motd,
             FeatureKeys.ServerLogs, FeatureKeys.PlayerMessages, FeatureKeys.MaxPlayers, FeatureKeys.Operators,
             FeatureKeys.WorldManagement, FeatureKeys.ModManagement, FeatureKeys.ManagedConfiguration,
             FeatureKeys.GracefulShutdown],
            Kind(FeatureKind.Management));
    }

    [Fact]
    public async Task UnimplementedFeaturesCannotBeDeclared()
    {
        var (result, issues) = await ValidateAsync(
            Configuration("vanilla", "latest", "player-count", "server-password"),
            Compose());

        Assert.Null(result);
        var issue = Assert.Single(issues);
        Assert.Equal("feature_not_implemented", issue.Code);
        Assert.Contains("no join password", issue.Message);
    }

    [Theory]
    [InlineData("player-kick")]
    [InlineData("whitelist")]
    [InlineData("player-messages")]
    [InlineData("operators")]
    [InlineData("server-logs")]
    public async Task AdministrationFeaturesVerifyOnlyWithTheItzgConsole(string feature)
    {
        var (verified, issues) = await ValidateAsync(Configuration("vanilla", "latest", feature), Compose());
        Assert.Empty(issues);
        Assert.Equal(FeatureVerification.Verified, Assert.Single(verified!.Features).Verification);

        // Another image offers no verifiable console, log or folder layout.
        var (rejected, reasons) = await ValidateAsync(
            Configuration("vanilla", "latest", feature), Compose(image: "example/minecraft:1"));
        Assert.Null(rejected);
        Assert.Equal("feature_incompatible", Assert.Single(reasons).Code);
    }

    [Fact]
    public async Task VanillaSampleRuntimeVerifiesOnlyCompatibleFeatures()
    {
        var (result, issues) = await ValidateAsync(
            Configuration("vanilla", "latest", "player-count", "tps", "mspt", "loaded-entities", "world-management"),
            Compose());

        Assert.Empty(issues);
        Assert.NotNull(result);
        Assert.All(result.Features, feature => Assert.Equal(FeatureVerification.Verified, feature.Verification));
        var runtime = MinecraftRuntime.Load(result.NormalizedConfigurationJson)!;
        Assert.Equal(MinecraftDistribution.Vanilla, runtime.Distribution);
        Assert.True(runtime.IsItzgImage);
        Assert.True(runtime.HasConsole);
        Assert.Equal("/data/unloaded_mods", runtime.Layout!.StagedModsDirectory);
        Assert.Equal("1000:1000", runtime.Layout.FileOwner);
    }

    [Theory]
    [InlineData("vanilla", "latest", "VANILLA", "LATEST", "mod-management", "Vanilla servers do not load mods")]
    [InlineData("paper", "latest", "PAPER", "LATEST", "mod-management", "plugins, not mods")]
    [InlineData("paper", "latest", "PAPER", "LATEST", "world-management", "separate folders")]
    [InlineData("fabric", "1.19.4", "FABRIC", "1.19.4", "tps", "requires Minecraft 1.20.3 or newer")]
    [InlineData("fabric", "1.12.2", "FABRIC", "1.12.2", "loaded-entities", "requires Minecraft 1.13 or newer")]
    public async Task IncompatibleFeaturesAreRejectedWithTheirReason(
        string distribution, string gameVersion, string type, string version, string feature, string reason)
    {
        var (result, issues) = await ValidateAsync(Configuration(distribution, gameVersion, feature), Compose(type, version));

        Assert.Null(result);
        var issue = Assert.Single(issues);
        Assert.Equal("feature_incompatible", issue.Code);
        Assert.Contains(reason, issue.Message);
    }

    [Fact]
    public async Task ComingSoonAndUnknownFeaturesAndAdaptersAreRejected()
    {
        // Loaded chunks are verified per runtime: Vanilla has no data source for them.
        var (_, chunks) = await ValidateAsync(Configuration("vanilla", "latest", "loaded-chunks"), Compose());
        Assert.Contains("only Paper servers provide", Assert.Single(chunks).Message);

        var (_, unknown) = await ValidateAsync(Configuration("vanilla", "latest", "teleport-everyone"), Compose());
        Assert.Equal("feature_not_registered", Assert.Single(unknown).Code);

        var (_, adapter) = await ValidateAsync(
            Configuration("vanilla", "latest").Replace("\"minecraft\",\"service\"", "\"terraria\",\"service\""), Compose());
        Assert.Equal("adapter_not_registered", Assert.Single(adapter).Code);

        var (_, game) = await ValidateAsync(Configuration("vanilla", "latest", "tps"), Compose(), game: "igdb:999");
        Assert.Equal("adapter_game_mismatch", Assert.Single(game).Code);
    }

    [Fact]
    public async Task DeclaredRuntimeMustMatchThePackage()
    {
        var (_, distribution) = await ValidateAsync(Configuration("fabric", "latest", "tps"), Compose("VANILLA"));
        Assert.Contains(distribution, issue => issue.Message.Contains("does not match the service's TYPE"));

        var (_, version) = await ValidateAsync(Configuration("vanilla", "1.21.1", "tps"), Compose(version: "1.20.1"));
        Assert.Contains(version, issue => issue.Message.Contains("does not match the service's VERSION"));

        var (_, service) = await ValidateAsync(
            Configuration("vanilla", "latest").Replace("\"service\":\"minecraft\"", "\"service\":\"proxy\""), Compose());
        Assert.Equal("adapter_service_missing", Assert.Single(service).Code);
    }

    [Fact]
    public async Task UnverifiableRuntimesNeverClaimDependentFeatures()
    {
        // A non-itzg image: Server List Ping works, but nothing that needs the console or layout.
        var (other, otherIssues) = await ValidateAsync(
            Configuration("vanilla", "latest", "player-count", "game-commands"), Compose(image: "example/minecraft:1"));
        Assert.Null(other);
        Assert.Contains("rcon-cli", Assert.Single(otherIssues).Message);

        // A per-server TYPE token makes the distribution unverifiable.
        var (configurable, configurableIssues) = await ValidateAsync(
            Configuration("fabric", "latest", "mod-management"), Compose(type: "{{playvia.loader}}"));
        Assert.Null(configurable);
        Assert.Contains("TYPE is configurable", Assert.Single(configurableIssues).Message);

        // Disabling RCON removes the console.
        var (noConsole, noConsoleIssues) = await ValidateAsync(
            Configuration("vanilla", "latest", "player-list"), Compose().Replace("EULA: \"TRUE\"", "EULA: \"TRUE\"\n      ENABLE_RCON: \"false\""));
        Assert.Null(noConsole);
        Assert.Contains("ENABLE_RCON", Assert.Single(noConsoleIssues).Message);

        // Player count needs a Server List Ping monitor of the adapter's service.
        var (noMonitor, noMonitorIssues) = await ValidateAsync(
            Configuration("vanilla", "latest", "player-count", "player-history"), Compose(), monitoring: null);
        Assert.Null(noMonitor);
        Assert.Equal(2, noMonitorIssues.Count);
    }

    [Fact]
    public async Task AVersionWithoutAdapterHasNoVerifiedFeatures()
    {
        var (result, issues) = await ValidateAsync(null!, Compose());
        Assert.Null(result);
        Assert.Empty(issues);
    }

    [Fact]
    public async Task UploadPersistsVerifiedFeaturesAndRejectsIncompatibleClaims()
    {
        await using var host = UploadPipelineHost.Create();
        Guid definitionId;
        await using (var scope = host.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
            var game = new Game { ExternalProvider = "igdb", ExternalGameId = "121" };
            var definition = new ServerDefinition
            {
                OwnerUserId = ServerLifecycleHost.Owner, GameId = game.Id, Name = "d", Slug = "d", Description = "d"
            };
            database.AddRange(game, definition);
            await database.SaveChangesAsync();
            definitionId = definition.Id;
        }

        async Task<Application.Dtos.VersionUploads.VersionUploadResult> UploadAsync(string version, string configuration)
        {
            using var archive = ZipBuilder.Create(("docker-compose.yml", Compose()));
            await using var scope = host.CreateScope();
            var request = UploadPipelineHost.CreateRequest(
                archive, ServerLifecycleHost.Owner, definitionId, version, ServerLifecycleHost.Manifest) with
            {
                MonitoringConfigurationJson = MinecraftMonitoring,
                AdapterConfigurationJson = configuration
            };
            return await scope.ServiceProvider.GetRequiredService<IVersionUploadPipeline>().UploadAsync(request, default);
        }

        var rejected = await UploadAsync("1.0.0", Configuration("vanilla", "latest", "tps", "mod-management"));
        Assert.False(rejected.Succeeded);
        Assert.Equal("adapter_configuration_invalid", rejected.ErrorCode);
        Assert.Equal(VersionUploadStage.ValidatingFeatures, rejected.Stage);

        var accepted = await UploadAsync("1.0.1", Configuration("vanilla", "latest", "tps", "game-commands"));
        Assert.True(accepted.Succeeded, accepted.ErrorMessage);

        await using var check = host.CreateScope();
        var saved = await check.ServiceProvider.GetRequiredService<PlayViaDbContext>().ServerDefinitionVersions
            .Include(item => item.Features).ThenInclude(item => item.AdapterFeature)
            .SingleAsync();
        Assert.Equal("1.0.1", saved.Version);
        Assert.Equal(Application.Services.Adapters.Minecraft.MinecraftCatalog.Id, saved.GameAdapterId);
        Assert.NotNull(saved.FeaturesVerifiedAt);
        Assert.Equal(["game-commands", "tps"], saved.Features.Select(item => item.AdapterFeature.Key).Order());
        Assert.All(saved.Features, item => Assert.Equal(FeatureVerification.Verified, item.Verification));
    }
}
