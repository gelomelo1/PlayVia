using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Tests;

public sealed class MyServersServiceTests
{
    private static async Task SetRunningSinceAsync(ServerLifecycleHost host, Guid serverId, DateTimeOffset since)
    {
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        var instance = await database.ServerInstances.SingleAsync(item => item.Id == serverId);
        instance.RunningSince = since;
        await database.SaveChangesAsync();
    }

    [Fact]
    public async Task OverviewReturnsCardsAggregatesMonitoringAndBackendUptime()
    {
        await using var host = ServerLifecycleHost.Create();
        var versionId = await host.PublishVersionAsync();
        var running = await host.CreateRunningServerAsync(versionId);
        var stopped = await host.CreateRunningServerAsync(versionId);
        var stop = await host.RequestAsync(stopped.ServerId, ServerOperationType.Stop);
        await host.ExecuteAsync(stop.OperationId);
        var creating = await host.CreateServerAsync(versionId);

        var now = new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero);
        await SetRunningSinceAsync(host, running.ServerId, now.AddHours(-2).AddMinutes(-5));
        host.Clock.Now = now;

        var overview = await host.OverviewAsync();

        Assert.Equal(3, overview.Summary.TotalServers);
        Assert.Equal(1, overview.Summary.RunningServers);
        Assert.Equal(3, overview.Summary.OnlinePlayers);
        Assert.True(overview.Summary.EstimatedMonthlyCost.IsPlaceholder);

        var runningCard = overview.Servers.Single(card => card.Id == running.ServerId);
        Assert.Equal(ServerLifecycleStatus.Running, runningCard.Status);
        Assert.Equal(HostingMode.Test, runningCard.HostingMode);
        Assert.Equal((2 * 60 + 5) * 60, runningCard.UptimeSeconds);
        Assert.Equal(MonitoringAvailability.Available, runningCard.Monitoring.Game.Availability);
        Assert.Equal(3, runningCard.Monitoring.Game.OnlinePlayers);
        Assert.Equal(8, runningCard.Monitoring.Game.MaxPlayers);
        Assert.Equal(MonitoringAvailability.Available, runningCard.Monitoring.Container.Availability);
        Assert.True(runningCard.Monitoring.Container.IsRunning);
        Assert.Equal(1.5, runningCard.Monitoring.Container.CpuPercent);
        Assert.Equal(new ServerActionsDto(false, true, true, true), runningCard.Actions);
        Assert.Null(runningCard.CurrentOperation);
        Assert.Equal("Sample definition", runningCard.Definition.Name);

        // The game monitor received the published loopback endpoint of the game port.
        var endpoint = Assert.Single(host.GameMonitor.Endpoints);
        Assert.Equal(new GameMonitorEndpoint("127.0.0.1", host.Runtime.GamePort), endpoint);

        var stoppedCard = overview.Servers.Single(card => card.Id == stopped.ServerId);
        Assert.Equal(ServerLifecycleStatus.Stopped, stoppedCard.Status);
        Assert.Null(stoppedCard.UptimeSeconds);
        Assert.Equal(MonitoringAvailability.NotRunning, stoppedCard.Monitoring.Game.Availability);
        // A stopped server can also be repaired in maintenance mode.
        Assert.Equal(new ServerActionsDto(true, false, true, false, CanStartMaintenance: true), stoppedCard.Actions);

        var creatingCard = overview.Servers.Single(card => card.Id == creating.ServerId);
        Assert.Equal(ServerLifecycleStatus.Creating, creatingCard.Status);
        Assert.NotNull(creatingCard.CurrentOperation);
        Assert.Equal("queued", creatingCard.CurrentOperation!.StageCode);
        Assert.All(creatingCard.CurrentOperation.Steps, step => Assert.Equal(ServerOperationStepState.Pending, step.State));
        Assert.Equal(new ServerActionsDto(false, false, false, false), creatingCard.Actions);
        Assert.Null(creatingCard.UptimeSeconds);

        // Uptime is recalculated on every request rather than counted by the client.
        host.Clock.Now = now.AddMinutes(10);
        var later = (await host.OverviewAsync()).Servers.Single(card => card.Id == running.ServerId);
        Assert.Equal((2 * 60 + 15) * 60, later.UptimeSeconds);
    }

    [Fact]
    public async Task FailedOperationStaysVisibleAndIsDistinguishableFromStopped()
    {
        await using var host = ServerLifecycleHost.Create();
        var versionId = await host.PublishVersionAsync();
        host.Runtime.CreateFailure = new ContainerRuntimeException(ContainerFailureKind.RuntimeUnavailable, "no docker");
        var failed = await host.CreateServerAsync(versionId);
        await host.ExecuteAsync(failed.OperationId);

        var card = Assert.Single((await host.OverviewAsync()).Servers);

        Assert.Equal(ServerLifecycleStatus.Failed, card.Status);
        Assert.Null(card.CurrentOperation);
        var failure = Assert.IsType<ServerOperationProgressDto>(card.LastFailedOperation);
        Assert.Equal("container_runtime_unavailable", failure.ErrorCode);
        Assert.Equal(ServerOperationStepState.Failed,
            failure.Steps.Single(step => step.Stage == ServerOperationStage.CreatingContainer).State);
        Assert.All(failure.Steps.TakeWhile(step => step.Stage != ServerOperationStage.CreatingContainer),
            step => Assert.Equal(ServerOperationStepState.Completed, step.State));
        // Recovery: deletion only; start is impossible without runtime resources.
        Assert.Equal(new ServerActionsDto(false, false, true, false), card.Actions);
    }

    [Fact]
    public async Task MonitoringFailureDoesNotChangeTheLifecycleOrHideOtherServers()
    {
        await using var host = ServerLifecycleHost.Create();
        var versionId = await host.PublishVersionAsync();
        var first = await host.CreateRunningServerAsync(versionId);
        var second = await host.CreateRunningServerAsync(versionId);
        host.GameMonitor.Respond = endpoint => throw new InvalidOperationException("game monitor crashed");

        var overview = await host.OverviewAsync();
        Assert.Equal(2, overview.Servers.Count);
        Assert.All(overview.Servers, card =>
        {
            Assert.Equal(ServerLifecycleStatus.Running, card.Status);
            Assert.Equal(MonitoringAvailability.Unavailable, card.Monitoring.Game.Availability);
            Assert.DoesNotContain("crashed", card.Monitoring.Game.Message);
        });
        Assert.Equal(0, overview.Summary.OnlinePlayers);

        host.GameMonitor.Respond = null;
        host.Runtime.InspectFailure = new ContainerRuntimeException(ContainerFailureKind.RuntimeUnavailable, "daemon down");
        overview = await host.OverviewAsync();
        Assert.All(overview.Servers, card =>
        {
            Assert.Equal(ServerLifecycleStatus.Running, card.Status);
            Assert.Equal(MonitoringAvailability.Unavailable, card.Monitoring.Container.Availability);
        });
        Assert.Equal(ServerRuntimeState.Running, (await host.InstanceAsync(first.ServerId)).RuntimeState);
        Assert.Equal(ServerRuntimeState.Running, (await host.InstanceAsync(second.ServerId)).RuntimeState);
    }

    [Fact]
    public async Task VersionsWithoutGameMonitoringReportNotConfigured()
    {
        await using var host = ServerLifecycleHost.Create();
        var versionId = await host.PublishVersionAsync(monitoring: null);
        await host.CreateRunningServerAsync(versionId);

        var card = Assert.Single((await host.OverviewAsync()).Servers);

        Assert.Equal(MonitoringAvailability.NotConfigured, card.Monitoring.Game.Availability);
        Assert.Null(card.Monitoring.Game.OnlinePlayers);
        Assert.Equal(MonitoringAvailability.Available, card.Monitoring.Container.Availability);
    }
}
