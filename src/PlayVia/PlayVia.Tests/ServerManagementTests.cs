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

        public async Task<T> MotdAsync<T>(Func<IServerMotdService, Task<T>> action)
        {
            await using var scope = Host.CreateScope();
            return await action(scope.ServiceProvider.GetRequiredService<IServerMotdService>());
        }

        public async Task<T> FilesAsync<T>(Func<IServerFileService, Task<T>> action)
        {
            await using var scope = Host.CreateScope();
            return await action(scope.ServiceProvider.GetRequiredService<IServerFileService>());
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

        // The service's /data for file commands (such as reading
        // server.properties); worlds and mods use the runtime's file set.
        public required string Storage { get; init; }

        public async ValueTask DisposeAsync()
        {
            await Host.DisposeAsync();
            if (Directory.Exists(Storage))
            {
                Directory.Delete(Storage, recursive: true);
            }
        }
    }

    internal static async Task<Minecraft> CreateAsync(
        string distribution = "vanilla",
        string type = "VANILLA",
        string version = "LATEST",
        string gameVersion = "latest",
        string[]? features = null,
        bool running = true,
        IReadOnlyDictionary<string, string?>? settings = null,
        PublisherType publisher = PublisherType.Community,
        // Further environment entries of the service, e.g. "LEVEL: \"world\"".
        string extraEnvironment = "",
        Action<IServiceCollection>? configure = null)
    {
        var slp = new FakeGameMonitor("minecraft-slp");
        var host = ServerLifecycleHost.Create(
            services =>
            {
                services.RemoveAll<IGameMonitor>();
                services.AddSingleton<IGameMonitor>(new FakeGameMonitor());
                services.AddSingleton<IGameMonitor>(slp);
                configure?.Invoke(services);
            },
            settings: settings);
        host.Runtime.ServiceName = "minecraft";
        var versionId = await host.PublishVersionAsync(
            AdapterRegistryTests.MinecraftMonitoring,
            AdapterRegistryTests.Compose(type, version, extra: extraEnvironment.Length == 0 ? "" : "      " + extraEnvironment),
            adapter: AdapterRegistryTests.Configuration(distribution, gameVersion, features ?? VanillaFeatures),
            publisher: publisher);
        var accepted = await host.CreateRunningServerAsync(versionId);
        var storage = Directory.CreateTempSubdirectory("playvia-data-").FullName;
        host.Runtime.LocalStorage = storage;
        var minecraft = new Minecraft { Host = host, Slp = slp, ServerId = accepted.ServerId, Storage = storage };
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
        // The game's administration rules come from its adapter.
        Assert.Equal(new ServerAdministrationRulesDto(16, 200, "Minecraft player names have 1-16 letters, digits or '_'."),
            details.Administration);
        Assert.Equal(FeatureAvailability.Available, Feature(details, FeatureKeys.Tps).Availability);
        // Registered and implemented, but Vanilla (this version) cannot provide it.
        var chunks = Feature(details, FeatureKeys.LoadedChunks);
        Assert.Equal(FeatureAvailability.Unsupported, chunks.Availability);
        Assert.Equal(FeatureVersionSupport.NotDeclared, chunks.VersionSupport);
        Assert.Contains("RCON", chunks.Requirements);
        var mods = Feature(details, FeatureKeys.ModManagement);
        Assert.Equal(FeatureAvailability.Unsupported, mods.Availability);
        Assert.Equal(FeatureVersionSupport.NotDeclared, mods.VersionSupport);
        Assert.True(mods.Implemented);
        Assert.Contains("does not declare", mods.Reason);
        Assert.Equal(FeatureVersionSupport.Verified, Feature(details, FeatureKeys.Tps).VersionSupport);

        // Registered without an implementation: shown, never offered.
        var password = Feature(details, FeatureKeys.ServerPassword);
        Assert.False(password.Implemented);
        Assert.Equal(FeatureAvailability.Unsupported, password.Availability);
        Assert.Contains("Not implemented by the adapter", password.Reason);

        // Every registered feature, in the registry's order, whatever its support.
        Assert.Equal(details.Features.OrderBy(item => item.DisplayOrder).Select(item => item.Key), details.Features.Select(item => item.Key));
        Assert.DoesNotContain(details.Features, item => item.Key == "container-cli");

        // The container command line is a runtime capability, independent of the adapter.
        Assert.Equal(FeatureAvailability.Available, details.ContainerTerminal.Availability);
        Assert.Equal(FeatureAvailability.Available, details.ResourceMetrics.Availability);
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
        Assert.Equal(FeatureAvailability.Unavailable, stopped.ContainerTerminal.Availability);
        Assert.Equal(FeatureAvailability.Available, stopped.ResourceMetrics.Availability);
        Assert.Contains("not running", stopped.Connection.UnavailableReason);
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

        var statistics = await scope.ServiceProvider.GetRequiredService<IServerManagementService>()
            .GetStatisticsAsync(ServerLifecycleHost.Owner, server.ServerId, default);
        Assert.NotEmpty(statistics.Statistics);
        Assert.All(statistics.Statistics, item => Assert.Equal(MetricState.Unsupported, item.State));
        Assert.All(statistics.Statistics, item => Assert.Null(item.Value));

        // Without an adapter the platform terminal is still offered.
        Assert.Equal(FeatureAvailability.Available, details.ContainerTerminal.Availability);
    }

    [Fact]
    public void HostingModesWithoutRuntimeAccessMakeFeaturesUnavailable()
    {
        var registry = Application.Services.Adapters.Minecraft.MinecraftCatalog.Entry;
        var adapter = new RegisteredAdapter(
            registry.Id, registry.Key, registry.Name, registry.Status, registry.SupportedGames,
            registry.Features.Select(item => new RegisteredFeature(
                item.Id, item.Key, item.Name, item.Description, item.Category, item.Kind, item.DisplayOrder,
                item.Status, item.Requirements, item.Unit)).ToArray());
        var card = new ServerCardEntry(
            Guid.NewGuid(), "s", Guid.NewGuid(), "igdb", "121", Guid.NewGuid(), "d", Guid.NewGuid(), "1",
            HostingMode.Byoc, ServerDesiredState.Running, ServerRuntimeState.Running, "runtime", DateTimeOffset.UtcNow,
            null, null, DateTimeOffset.UtcNow, null);
        var context = new ServerManagementContext(
            card, PublisherType.Platform, "{}", 1, "{}", adapter, "{}", DateTimeOffset.UtcNow,
            [new VersionFeatureEntry(FeatureKeys.Tps, FeatureVerification.Verified, "ok"),
             new VersionFeatureEntry(FeatureKeys.PlayerHistory, FeatureVerification.Verified, "ok")],
            [adapter], null);
        var evaluator = new ServerCapabilityEvaluator(
            new DeploymentStrategyResolver([new ByocDeploymentStrategy()]),
            new GameAdapterRegistry([new Application.Services.Adapters.Minecraft.MinecraftAdapter(TimeProvider.System)]));

        var tps = evaluator.Evaluate(context, FeatureKeys.Tps);
        Assert.Equal(FeatureAvailability.Unavailable, tps.Availability);
        Assert.Equal("Bring Your Own Cloud hosting is not available yet.", tps.Reason);
        // Recorded history needs no runtime access.
        Assert.Equal(FeatureAvailability.Available, evaluator.Evaluate(context, FeatureKeys.PlayerHistory).Availability);

        var exception = Assert.Throws<ServerRequestException>(() => evaluator.Require(context, FeatureKeys.Tps));
        Assert.Equal("feature_unavailable", exception.ErrorCode);
        Assert.Equal(ServerRequestFailureKind.Conflict, exception.Kind);

        // The container command line has the same hosting-mode boundary.
        var terminal = evaluator.EvaluateRuntime(context, requiresRunning: true);
        Assert.Equal(FeatureAvailability.Unavailable, terminal.Availability);
        Assert.Equal("Bring Your Own Cloud hosting is not available yet.", terminal.Reason);
    }

    [Fact]
    public async Task LiveStatisticsAreReadFromTheServerAndNeverInvented()
    {
        await using var server = await CreateAsync();
        server.Runtime.OnExec = Console(new Dictionary<string, string>
        {
            ["tick query"] = "The game is running normally\nTarget tick rate: 20.0 per second.\nAverage time per tick: 4.0ms (Target: 50.0ms)",
            ["execute if entity @e"] = "Test passed, count: 42",
            ["list"] = "There are 3 of a max of 8 players online: Steve, Alex, Notch"
        });

        var statistics = await server.ManageAsync(service => service.GetStatisticsAsync(ServerLifecycleHost.Owner, server.ServerId, default));
        ServerStatisticDto Statistic(string key) => statistics.Statistics.Single(item => item.Feature.Key == key);

        // Exactly the query-type features of the registry, in registry order.
        Assert.Equal(
            [FeatureKeys.PlayerCount, FeatureKeys.PlayerList, FeatureKeys.Tps, FeatureKeys.Mspt,
             FeatureKeys.LoadedEntities, FeatureKeys.LoadedChunks, FeatureKeys.PlayerHistory],
            statistics.Statistics.Select(item => item.Feature.Key).ToArray());
        Assert.Equal(3, Statistic(FeatureKeys.PlayerCount).Value);
        Assert.Equal(8, Statistic(FeatureKeys.PlayerCount).Maximum);
        Assert.Equal(20, Statistic(FeatureKeys.Tps).Value);
        Assert.Equal(4, Statistic(FeatureKeys.Mspt).Value);
        Assert.Equal(42, Statistic(FeatureKeys.LoadedEntities).Value);
        var chunks = Statistic(FeatureKeys.LoadedChunks);
        Assert.Equal(MetricState.Unsupported, chunks.State);
        Assert.Null(chunks.Value);
        Assert.Contains("Paper", chunks.Message);
        Assert.DoesNotContain(server.Runtime.Commands, command => command.Arguments[^1] == "paper chunkinfo");
        Assert.Equal(["Steve", "Alex", "Notch"], Statistic(FeatureKeys.PlayerList).Items);
        // Nothing is recorded yet, so no history value is shown.
        Assert.Equal(MetricState.Unavailable, Statistic(FeatureKeys.PlayerHistory).State);
        Assert.Null(Statistic(FeatureKeys.PlayerHistory).Value);
        // TPS and MSPT share a single /tick query.
        Assert.Single(server.Runtime.Commands, command => command.Arguments[^1] == "tick query");

        // A failing console makes values unavailable; it never substitutes numbers.
        server.Runtime.OnExec = arguments => arguments[0] == "rcon-cli" ? new ContainerCommandResult(1, "", false) : null;
        var failing = await server.ManageAsync(service => service.GetStatisticsAsync(ServerLifecycleHost.Owner, server.ServerId, default));
        var tps = failing.Statistics.Single(item => item.Feature.Key == FeatureKeys.Tps);
        Assert.Equal(MetricState.Unavailable, tps.State);
        Assert.Null(tps.Value);
    }

    [Fact]
    public async Task StatisticsOfStoppedServersAndUndeclaredFeaturesAreExplained()
    {
        await using var stopped = await CreateAsync(running: false);
        var statistics = await stopped.ManageAsync(service => service.GetStatisticsAsync(ServerLifecycleHost.Owner, stopped.ServerId, default));
        Assert.All(
            statistics.Statistics.Where(item => item.Feature.Key is not (FeatureKeys.LoadedChunks or FeatureKeys.PlayerHistory)),
            item => Assert.Equal(MetricState.NotRunning, item.State));

        await using var minimal = await CreateAsync(features: ["player-count"]);
        var minimalStatistics = await minimal.ManageAsync(service => service.GetStatisticsAsync(ServerLifecycleHost.Owner, minimal.ServerId, default));
        var tps = minimalStatistics.Statistics.Single(item => item.Feature.Key == FeatureKeys.Tps);
        Assert.Equal(MetricState.Unsupported, tps.State);
        Assert.Contains("does not declare", tps.Message);
        Assert.Equal(MetricState.Available, minimalStatistics.Statistics.Single(item => item.Feature.Key == FeatureKeys.PlayerCount).State);
        Assert.Equal(MetricState.Unsupported, minimalStatistics.Statistics.Single(item => item.Feature.Key == FeatureKeys.PlayerList).State);
        Assert.DoesNotContain(minimal.Runtime.Commands, command => command.Arguments[0] == "rcon-cli");
    }

    [Fact]
    public async Task ResourceUsageComesFromTheRuntimeAndIsExplainedWhenStopped()
    {
        await using var server = await CreateAsync();
        var usage = await server.ManageAsync(service => service.GetResourceUsageAsync(ServerLifecycleHost.Owner, server.ServerId, default));
        Assert.Equal(MetricState.Available, usage.State);
        Assert.Equal(1.5, usage.CpuPercent);
        Assert.Equal(100 * 1024 * 1024, usage.MemoryUsageBytes);
        Assert.Equal(2L * 1024 * 1024 * 1024, usage.MemoryLimitBytes);
        Assert.Equal(4.88, usage.MemoryPercent);

        await server.RunAsync(service => service.RequestShutdownAsync(
            ServerLifecycleHost.Owner, server.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(), default));
        var stopped = await server.ManageAsync(service => service.GetResourceUsageAsync(ServerLifecycleHost.Owner, server.ServerId, default));
        Assert.Equal(MetricState.NotRunning, stopped.State);
        Assert.Null(stopped.CpuPercent);
        Assert.Null(stopped.MemoryUsageBytes);
    }

    [Fact]
    public async Task DetailsDescribeTheConnectionAndHostingOfATestServer()
    {
        await using var server = await CreateAsync();
        var details = (await server.ManageAsync(service => service.GetDetailsAsync(ServerLifecycleHost.Owner, server.ServerId, default)))!;

        Assert.Equal("127.0.0.1", details.Connection.IpAddress);
        Assert.Equal(server.Runtime.GamePort, details.Connection.Port);
        Assert.Equal($"127.0.0.1:{server.Runtime.GamePort}", details.Connection.Address);
        Assert.Contains("loopback", details.Connection.Note);
        Assert.Equal(HostingMode.Test, details.Hosting.HostingMode);
        Assert.Contains("Local", details.Hosting.Provider);
        Assert.Contains("Local machine", details.Hosting.Region);
        Assert.Equal("Local Docker runtime", details.Hosting.Instance);
        Assert.False(details.Hosting.Billing.Available);
        Assert.Null(details.Hosting.Billing.MonthlyCost);
        Assert.Equal("latest", details.GameVersion.Declared);
        Assert.Equal("1.21", details.GameVersion.Reported);
    }

    [Theory]
    [InlineData(HostingMode.Local, "Your local machine")]
    [InlineData(HostingMode.Byoc, "Not known yet")]
    [InlineData(HostingMode.PlayViaHosted, "Not available")]
    public void EveryHostingModeDescribesEveryConnectionAndRuntimeValue(HostingMode mode, string region)
    {
        var hosting = Application.Mappings.ServerHostingMappings.Describe(mode, null);
        Assert.False(string.IsNullOrWhiteSpace(hosting.Provider));
        Assert.StartsWith(region, hosting.Region);
        Assert.False(string.IsNullOrWhiteSpace(hosting.Instance));
        Assert.False(hosting.Billing.Available);
        Assert.Null(hosting.Billing.MonthlyCost);
        Assert.False(string.IsNullOrWhiteSpace(hosting.Billing.Message));

        var connection = Application.Mappings.ServerHostingMappings.Connection(
            mode, ServerLifecycleStatus.Stopped, new ServerReadiness("game", 25565),
            new ContainerMonitorSnapshot(MonitoringAvailability.NotRunning, null, null, null));
        Assert.Null(connection.IpAddress);
        Assert.Null(connection.Port);
        Assert.Null(connection.Address);
        Assert.NotNull(connection.UnavailableReason);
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
            await scope.ServiceProvider.GetRequiredService<IServerMetricSamplingJob>().ExecuteAsync(default);
        }

        await RunJobAsync();
        // Within the interval nothing new is written.
        await RunJobAsync();

        await using (var scope = server.Host.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IServerManagementRepository>().AddMetricSamplesAsync(
                [new MetricSample(server.ServerId, "player-count", DateTimeOffset.UtcNow.AddHours(-30), 2),
                 new MetricSample(server.ServerId, "player-count", DateTimeOffset.UtcNow.AddDays(-8), 1)],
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

        // CPU and memory come from the runtime with the same sampling run.
        var cpu = await server.ManageAsync(service => service.GetHistoryAsync(ServerLifecycleHost.Owner, server.ServerId, "cpu-percent", 24, default));
        Assert.Equal(1.5, Assert.Single(cpu.Points).Value);
        Assert.Equal("% of one CPU core", cpu.Unit);
        var memory = await server.ManageAsync(service => service.GetHistoryAsync(ServerLifecycleHost.Owner, server.ServerId, "memory-bytes", 24, default));
        Assert.Equal(100 * 1024 * 1024, Assert.Single(memory.Points).Value);

        // The next run prunes samples older than the retention period.
        await RunJobAsync();
        await using (var scope = server.Host.CreateScope())
        {
            Assert.Equal(2, await scope.ServiceProvider.GetRequiredService<PlayViaDbContext>().ServerMetricSamples
                .CountAsync(sample => sample.Metric == "player-count"));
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
            await scope.ServiceProvider.GetRequiredService<IServerMetricSamplingJob>().ExecuteAsync(default);
        }

        var history = await server.ManageAsync(service =>
            service.GetHistoryAsync(ServerLifecycleHost.Owner, server.ServerId, "player-count", 24, default));
        Assert.Empty(history.Points);
        Assert.Contains("No observations", history.Message);
    }
}
