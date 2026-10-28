using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;
using PlayVia.Application.Services.Adapters;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Tests;

// Server details, metrics, history, console, shutdown and configuration use
// cases with the real services, repositories and pipeline; only the container
// runtime (with a small fake filesystem) and the Server List Ping monitor are fakes.
public sealed class ServerManagementTests
{
    public static readonly string[] VanillaFeatures =
    [
        "player-count", "player-list", "tps", "mspt", "loaded-entities", "player-history",
        "graceful-shutdown", "game-commands", "managed-configuration", "world-management"
    ];

    internal sealed class Minecraft : IAsyncDisposable
    {
        public required ServerLifecycleHost Host { get; init; }
        public required FakeGameMonitor Slp { get; init; }
        public Guid ServerId { get; set; }
        public FakeContainerRuntime Runtime => Host.Runtime;

        public async Task<T> ManageAsync<T>(Func<IServerManagementService, Task<T>> action)
        {
            await using var scope = Host.CreateScope();
            return await action(scope.ServiceProvider.GetRequiredService<IServerManagementService>());
        }

        public async Task<T> ContentAsync<T>(Func<IServerContentService, Task<T>> action)
        {
            await using var scope = Host.CreateScope();
            return await action(scope.ServiceProvider.GetRequiredService<IServerContentService>());
        }

        public async Task<ServerOperationAcceptedDto> RunAsync(Func<IServerManagementService, Task<ServerOperationAcceptedDto>> request)
        {
            var accepted = await ManageAsync(request);
            await Host.ExecuteAsync(accepted.OperationId);
            return accepted;
        }

        public ValueTask DisposeAsync() => Host.DisposeAsync();
    }

    internal static async Task<Minecraft> CreateAsync(
        string distribution = "vanilla",
        string type = "VANILLA",
        string version = "LATEST",
        string gameVersion = "latest",
        string[]? features = null,
        bool running = true,
        IReadOnlyDictionary<string, string?>? settings = null,
        PublisherType publisher = PublisherType.Community)
    {
        var slp = new FakeGameMonitor("minecraft-slp");
        var host = ServerLifecycleHost.Create(
            services =>
            {
                services.RemoveAll<IGameMonitor>();
                services.AddSingleton<IGameMonitor>(new FakeGameMonitor());
                services.AddSingleton<IGameMonitor>(slp);
            },
            settings: settings);
        host.Runtime.ServiceName = "minecraft";
        var versionId = await host.PublishVersionAsync(
            AdapterRegistryTests.MinecraftMonitoring,
            AdapterRegistryTests.Compose(type, version),
            adapter: AdapterRegistryTests.Configuration(distribution, gameVersion, features ?? VanillaFeatures),
            publisher: publisher);
        var accepted = await host.CreateRunningServerAsync(versionId);
        var minecraft = new Minecraft { Host = host, Slp = slp, ServerId = accepted.ServerId };
        if (!running)
        {
            await minecraft.RunAsync(service => service.RequestShutdownAsync(
                ServerLifecycleHost.Owner, accepted.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(), default));
        }

        host.Runtime.Calls.Clear();
        host.Runtime.Commands.Clear();
        return minecraft;
    }

    internal static Func<IReadOnlyList<string>, ContainerCommandResult?> Console(Dictionary<string, string> responses) =>
        arguments => arguments[0] == "rcon-cli"
            ? responses.TryGetValue(arguments[^1], out var output)
                ? new ContainerCommandResult(0, output, false)
                : new ContainerCommandResult(0, "", false)
            : null;

    private static async Task<ServerRequestException> RejectedAsync(Func<Task> action) =>
        await Assert.ThrowsAsync<ServerRequestException>(action);

    private static ServerFeatureDto Feature(ServerDetailsDto details, string key) =>
        details.Features.Single(feature => feature.Key == key);

    [Fact]
    public async Task DetailsReportFeatureAvailabilityFromRegistryVerificationAndState()
    {
        await using var server = await CreateAsync();
        var owner = ServerLifecycleHost.Owner;

        var details = (await server.ManageAsync(service => service.GetDetailsAsync(owner, server.ServerId, default)))!;
        Assert.False(details.Definition.IsOfficial);
        Assert.Equal("minecraft", details.Adapter!.Key);
        Assert.NotNull(details.Adapter.FeaturesVerifiedAt);
        Assert.Equal(FeatureAvailability.Available, Feature(details, FeatureKeys.Tps).Availability);
        Assert.Equal(FeatureAvailability.ComingSoon, Feature(details, FeatureKeys.LoadedChunks).Availability);
        Assert.Equal(FeatureAvailability.ComingSoon, Feature(details, FeatureKeys.ContainerCommands).Availability);
        var mods = Feature(details, FeatureKeys.ModManagement);
        Assert.Equal(FeatureAvailability.Unsupported, mods.Availability);
        Assert.Contains("does not declare", mods.Reason);
        Assert.True(details.Actions.CanRestart);
        Assert.True(details.Actions.ShutdownCountdownSupported);
        Assert.NotNull(details.RunningSince);

        // Another owner's server is indistinguishable from a missing one.
        Assert.Null(await server.ManageAsync(service => service.GetDetailsAsync(ServerLifecycleHost.OtherOwner, server.ServerId, default)));

        await server.RunAsync(service => service.RequestShutdownAsync(
            owner, server.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(), default));
        var stopped = (await server.ManageAsync(service => service.GetDetailsAsync(owner, server.ServerId, default)))!;
        Assert.Equal(FeatureAvailability.Unavailable, Feature(stopped, FeatureKeys.Tps).Availability);
        Assert.Equal("Start the server to use this feature.", Feature(stopped, FeatureKeys.Tps).Reason);
        // File and configuration features do not need a running server.
        Assert.Equal(FeatureAvailability.Available, Feature(stopped, FeatureKeys.ManagedConfiguration).Availability);
        Assert.False(stopped.Actions.CanRestart);
        Assert.False(stopped.Actions.ShutdownCountdownSupported);
    }

    [Fact]
    public async Task VersionsWithoutAnAdapterReportUnknownFeaturesInsteadOfGuessing()
    {
        await using var host = ServerLifecycleHost.Create();
        var server = await host.CreateRunningServerAsync(await host.PublishVersionAsync(publisher: PublisherType.Platform));
        await using var scope = host.CreateScope();
        var details = (await scope.ServiceProvider.GetRequiredService<IServerManagementService>()
            .GetDetailsAsync(ServerLifecycleHost.Owner, server.ServerId, default))!;

        Assert.True(details.Definition.IsOfficial);
        Assert.Null(details.Adapter);
        Assert.Equal(FeatureAvailability.Unknown, Feature(details, FeatureKeys.Tps).Availability);
        Assert.Contains("does not declare an adapter", Feature(details, FeatureKeys.Tps).Reason);
        Assert.False(details.Actions.GracefulShutdownSupported);
        Assert.NotNull(details.Actions.ShutdownNotice);

        var metrics = await scope.ServiceProvider.GetRequiredService<IServerManagementService>()
            .GetMetricsAsync(ServerLifecycleHost.Owner, server.ServerId, default);
        Assert.All(metrics.Metrics, metric => Assert.Equal(MetricState.Unsupported, metric.State));
        Assert.All(metrics.Metrics, metric => Assert.Null(metric.Value));
    }

    [Fact]
    public void HostingModesWithoutRuntimeAccessMakeFeaturesUnavailable()
    {
        var registry = AdapterCatalog.Minecraft;
        var adapter = new RegisteredAdapter(
            registry.Id, registry.Key, registry.Name, registry.Status, registry.SupportedGames,
            registry.Features.Select(item => new RegisteredFeature(
                item.Id, item.Key, item.Name, item.Description, item.Category, item.Status, item.Requirements, item.Unit)).ToArray());
        var card = new ServerCardEntry(
            Guid.NewGuid(), "s", Guid.NewGuid(), "igdb", "121", Guid.NewGuid(), "d", Guid.NewGuid(), "1",
            HostingMode.Byoc, ServerDesiredState.Running, ServerRuntimeState.Running, "runtime", DateTimeOffset.UtcNow,
            null, null, DateTimeOffset.UtcNow, null);
        var context = new ServerManagementContext(
            card, PublisherType.Platform, "{}", 1, "{}", adapter, "{}", DateTimeOffset.UtcNow,
            [new VersionFeatureEntry(FeatureKeys.Tps, FeatureVerification.Verified, "ok"),
             new VersionFeatureEntry(FeatureKeys.PlayerHistory, FeatureVerification.Verified, "ok")],
            [adapter], null);
        var evaluator = new ServerCapabilityEvaluator(new DeploymentStrategyResolver([new ByocDeploymentStrategy()]));

        var tps = evaluator.Evaluate(context, FeatureKeys.Tps);
        Assert.Equal(FeatureAvailability.Unavailable, tps.Availability);
        Assert.Equal("Bring Your Own Cloud hosting is not available yet.", tps.Reason);
        // Recorded history needs no runtime access.
        Assert.Equal(FeatureAvailability.Available, evaluator.Evaluate(context, FeatureKeys.PlayerHistory).Availability);

        var exception = Assert.Throws<ServerRequestException>(() => evaluator.Require(context, FeatureKeys.Tps));
        Assert.Equal("feature_unavailable", exception.ErrorCode);
        Assert.Equal(ServerRequestFailureKind.Conflict, exception.Kind);
    }

    [Fact]
    public async Task LiveMetricsAreReadFromTheServerAndNeverInvented()
    {
        await using var server = await CreateAsync();
        server.Runtime.OnExec = Console(new Dictionary<string, string>
        {
            ["tick query"] = "The game is running normally\nTarget tick rate: 20.0 per second.\nAverage time per tick: 4.0ms (Target: 50.0ms)",
            ["execute if entity @e"] = "Test passed, count: 42",
            ["list"] = "There are 3 of a max of 8 players online: Steve, Alex, Notch"
        });

        var metrics = await server.ManageAsync(service => service.GetMetricsAsync(ServerLifecycleHost.Owner, server.ServerId, default));
        double? Value(string key) => metrics.Metrics.Single(metric => metric.Key == key).Value;

        Assert.Equal(3, Value(FeatureKeys.PlayerCount));
        Assert.Equal(20, Value(FeatureKeys.Tps));
        Assert.Equal(4, Value(FeatureKeys.Mspt));
        Assert.Equal(42, Value(FeatureKeys.LoadedEntities));
        var chunks = metrics.Metrics.Single(metric => metric.Key == FeatureKeys.LoadedChunks);
        Assert.Equal(MetricState.Unsupported, chunks.State);
        Assert.Null(chunks.Value);
        Assert.Contains("do not report loaded chunks", chunks.Message);
        Assert.Equal(["Steve", "Alex", "Notch"], metrics.Players.Names);
        Assert.True(metrics.Players.NamesSupported);
        // TPS and MSPT share a single /tick query.
        Assert.Single(server.Runtime.Commands, command => command.Arguments[^1] == "tick query");

        // A failing console makes values unavailable; it never substitutes numbers.
        server.Runtime.OnExec = arguments => arguments[0] == "rcon-cli" ? new ContainerCommandResult(1, "", false) : null;
        var failing = await server.ManageAsync(service => service.GetMetricsAsync(ServerLifecycleHost.Owner, server.ServerId, default));
        var tps = failing.Metrics.Single(metric => metric.Key == FeatureKeys.Tps);
        Assert.Equal(MetricState.Unavailable, tps.State);
        Assert.Null(tps.Value);
    }

    [Fact]
    public async Task MetricsOfStoppedServersAndUndeclaredFeaturesAreExplained()
    {
        await using var stopped = await CreateAsync(running: false);
        var metrics = await stopped.ManageAsync(service => service.GetMetricsAsync(ServerLifecycleHost.Owner, stopped.ServerId, default));
        Assert.All(
            metrics.Metrics.Where(metric => metric.Key != FeatureKeys.LoadedChunks),
            metric => Assert.Equal(MetricState.NotRunning, metric.State));

        await using var minimal = await CreateAsync(features: ["player-count"]);
        var minimalMetrics = await minimal.ManageAsync(service => service.GetMetricsAsync(ServerLifecycleHost.Owner, minimal.ServerId, default));
        var tps = minimalMetrics.Metrics.Single(metric => metric.Key == FeatureKeys.Tps);
        Assert.Equal(MetricState.Unsupported, tps.State);
        Assert.Contains("does not declare", tps.Message);
        Assert.Equal(MetricState.Available, minimalMetrics.Metrics.Single(metric => metric.Key == FeatureKeys.PlayerCount).State);
        Assert.False(minimalMetrics.Players.NamesSupported);
        Assert.DoesNotContain(minimal.Runtime.Commands, command => command.Arguments[0] == "rcon-cli");
    }

    [Fact]
    public async Task GameCommandsAreValidatedAndAuthorizedOnTheServer()
    {
        await using var server = await CreateAsync();
        server.Runtime.OnExec = Console(new Dictionary<string, string> { ["say hello"] = "§e[Server] hello\u0007" });
        var owner = ServerLifecycleHost.Owner;

        var result = await server.ManageAsync(service =>
            service.ExecuteCommandAsync(owner, server.ServerId, new ConsoleCommandRequest("/say hello"), default));
        Assert.Equal("say hello", result.Command);
        Assert.Equal("[Server] hello", result.Output);
        Assert.Equal(["rcon-cli", "--", "say hello"], Assert.Single(server.Runtime.Commands).Arguments);

        var reserved = await RejectedAsync(() => server.ManageAsync(service =>
            service.ExecuteCommandAsync(owner, server.ServerId, new ConsoleCommandRequest("stop"), default)));
        Assert.Equal("command_reserved", reserved.ErrorCode);

        var foreign = await RejectedAsync(() => server.ManageAsync(service =>
            service.ExecuteCommandAsync(ServerLifecycleHost.OtherOwner, server.ServerId, new ConsoleCommandRequest("say hi"), default)));
        Assert.Equal(ServerRequestFailureKind.NotFound, foreign.Kind);
        Assert.Single(server.Runtime.Commands);

        await using var undeclared = await CreateAsync(features: ["player-count"]);
        var unsupported = await RejectedAsync(() => undeclared.ManageAsync(service =>
            service.ExecuteCommandAsync(owner, undeclared.ServerId, new ConsoleCommandRequest("say hi"), default)));
        Assert.Equal("feature_unavailable", unsupported.ErrorCode);
    }

    [Fact]
    public async Task PlayerHistoryRecordsRealObservationsOnlyAndQueriesTheRequestedRange()
    {
        await using var server = await CreateAsync();
        server.Slp.Respond = _ => new GameMonitorSnapshot(MonitoringAvailability.Available, null, 5, 8, ObservedAt: DateTimeOffset.UtcNow);

        async Task RunJobAsync()
        {
            await using var scope = server.Host.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IPlayerHistoryJob>().ExecuteAsync(default);
        }

        await RunJobAsync();
        // Within the interval nothing new is written.
        await RunJobAsync();

        await using (var scope = server.Host.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IServerManagementRepository>().AddMetricSamplesAsync(
                "player-count",
                [(server.ServerId, DateTimeOffset.UtcNow.AddHours(-30), 2), (server.ServerId, DateTimeOffset.UtcNow.AddDays(-8), 1)],
                default);
        }

        var day = await server.ManageAsync(service => service.GetHistoryAsync(ServerLifecycleHost.Owner, server.ServerId, "player-count", 24, default));
        var point = Assert.Single(day.Points);
        Assert.Equal(5, point.Value);
        Assert.Equal(FeatureAvailability.Available, day.Availability);
        Assert.Equal(TimeSpan.FromHours(24), day.To - day.From);
        Assert.Equal(300, day.SampleIntervalSeconds);

        var twoDays = await server.ManageAsync(service => service.GetHistoryAsync(ServerLifecycleHost.Owner, server.ServerId, "player-count", 48, default));
        Assert.Equal(2, twoDays.Points.Count);

        // The next run prunes samples older than the retention period.
        await RunJobAsync();
        await using (var scope = server.Host.CreateScope())
        {
            Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<PlayViaDbContext>().ServerMetricSamples.CountAsync());
        }

        Assert.Equal("range_invalid", (await RejectedAsync(() => server.ManageAsync(service =>
            service.GetHistoryAsync(ServerLifecycleHost.Owner, server.ServerId, "player-count", 0, default)))).ErrorCode);
        Assert.Equal("metric_not_supported", (await RejectedAsync(() => server.ManageAsync(service =>
            service.GetHistoryAsync(ServerLifecycleHost.Owner, server.ServerId, "tps", 24, default)))).ErrorCode);
    }

    [Fact]
    public async Task UnreachableServersProduceNoHistorySamples()
    {
        await using var server = await CreateAsync();
        server.Slp.Respond = _ => GameMonitorSnapshot.Unavailable(MonitoringAvailability.Unreachable, "unreachable");
        await using (var scope = server.Host.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IPlayerHistoryJob>().ExecuteAsync(default);
        }

        var history = await server.ManageAsync(service =>
            service.GetHistoryAsync(ServerLifecycleHost.Owner, server.ServerId, "player-count", 24, default));
        Assert.Empty(history.Points);
        Assert.Contains("No observations", history.Message);
    }
}
