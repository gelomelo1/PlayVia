using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;
using PlayVia.Infrastructure.Servers;

namespace PlayVia.Tests;

public sealed class ServerLifecyclePipelineTests
{
    private sealed class StageRecorder
    {
        public List<ServerOperationStage> Stages { get; } = [];
    }

    private sealed class RecordingReporter(IServerOperationProgressReporter inner, StageRecorder recorder)
        : IServerOperationProgressReporter
    {
        public Task ReportStageAsync(Guid operationId, ServerOperationStage stage, CancellationToken cancellationToken)
        {
            recorder.Stages.Add(stage);
            return inner.ReportStageAsync(operationId, stage, cancellationToken);
        }

        public Task ReportSucceededAsync(Guid operationId, string? resultJson, CancellationToken cancellationToken)
        {
            recorder.Stages.Add(ServerOperationStage.Completed);
            return inner.ReportSucceededAsync(operationId, resultJson, cancellationToken);
        }

        public Task ReportScheduleAsync(Guid operationId, DateTimeOffset? scheduledFor, CancellationToken cancellationToken) =>
            inner.ReportScheduleAsync(operationId, scheduledFor, cancellationToken);

        public Task ReportFailedAsync(Guid operationId, ServerOperationFailure failure, CancellationToken cancellationToken)
        {
            recorder.Stages.Add(ServerOperationStage.Failed);
            return inner.ReportFailedAsync(operationId, failure, cancellationToken);
        }
    }

    private static ServerLifecycleHost CreateHost(StageRecorder? recorder = null, bool testHostingEnabled = true) =>
        ServerLifecycleHost.Create(
            services =>
            {
                if (recorder is not null)
                {
                    services.AddScoped<IServerOperationProgressReporter>(provider => new RecordingReporter(
                        ActivatorUtilities.CreateInstance<DatabaseServerOperationProgressReporter>(provider), recorder));
                }
            },
            testHostingEnabled);

    private static IReadOnlyList<ServerIssue> Issues(string json) =>
        JsonSerializer.Deserialize<List<ServerIssue>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    [Fact]
    public async Task CreateAcceptsWithoutRuntimeWorkThenRunsEveryStageAndStartsTheServer()
    {
        var recorder = new StageRecorder();
        await using var host = CreateHost(recorder);
        var versionId = await host.PublishVersionAsync();
        string? renderedCompose = null;
        host.Runtime.OnCreate = async request =>
        {
            await using var stream = await request.Workspace.OpenReadAsync("docker-compose.yml", default);
            renderedCompose = await new StreamReader(stream).ReadToEndAsync();
        };

        var accepted = await host.CreateServerAsync(versionId);

        // Accepted only: nothing has touched the runtime yet.
        Assert.Equal(ServerOperationType.Create, accepted.Type);
        Assert.Equal(ServerOperationStatus.Pending, accepted.Status);
        Assert.Equal([accepted.OperationId], host.Dispatcher.Dispatched);
        Assert.Empty(host.Runtime.Calls);
        var pending = await host.InstanceAsync(accepted.ServerId);
        Assert.Equal(ServerDesiredState.Running, pending.DesiredState);
        Assert.Equal(ServerRuntimeState.Unknown, pending.RuntimeState);

        await host.ExecuteAsync(accepted.OperationId);

        Assert.Equal(
            [
                ServerOperationStage.ValidatingRequest,
                ServerOperationStage.ResolvingVersion,
                ServerOperationStage.PreparingArtifacts,
                ServerOperationStage.ApplyingConfiguration,
                ServerOperationStage.CreatingContainer,
                ServerOperationStage.StartingServer,
                ServerOperationStage.VerifyingRuntime,
                ServerOperationStage.Completed
            ],
            recorder.Stages);
        var operation = await host.OperationAsync(accepted.OperationId);
        Assert.Equal(ServerOperationStatus.Succeeded, operation.Status);
        Assert.Equal("completed", operation.StageCode);
        Assert.NotNull(operation.StartedAt);
        Assert.NotNull(operation.CompletedAt);

        var instance = await host.InstanceAsync(accepted.ServerId);
        Assert.Equal(ServerRuntimeState.Running, instance.RuntimeState);
        Assert.Equal($"playvia-server-{accepted.ServerId:N}", instance.RuntimeId);
        Assert.NotNull(instance.RunningSince);
        Assert.Contains("create", host.Runtime.Calls);
        Assert.Contains("start-existing", host.Runtime.Calls);
        Assert.Contains("wait", host.Runtime.Calls);

        // The user's configuration was rendered into the durable server workspace.
        Assert.Contains("SERVER_NAME: \"Hello World\"", renderedCompose);
        Assert.Contains("MAX_PLAYERS: \"8\"", renderedCompose);
        Assert.True(Directory.Exists(Path.Combine(host.ServerDirectory, accepted.ServerId.ToString("N"))));
    }

    [Fact]
    public async Task RepeatedExecutionOfOneOperationNeverRepeatsItsSideEffects()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        var accepted = await host.CreateServerAsync(versionId);

        await host.ExecuteAsync(accepted.OperationId);
        await host.ExecuteAsync(accepted.OperationId);

        Assert.Single(host.Runtime.Calls, call => call == "create");
        Assert.Single(host.Runtime.Calls, call => call == "start-existing");
    }

    [Fact]
    public async Task AlreadyRunningOperationIsLeftToItsExecutor()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        var accepted = await host.CreateServerAsync(versionId);
        await using (var scope = host.CreateScope())
        {
            var claim = await scope.ServiceProvider.GetRequiredService<IServerLifecycleRepository>()
                .ClaimAsync(accepted.OperationId, DateTimeOffset.UtcNow, default);
            Assert.Equal(ClaimOutcome.Claimed, claim.Outcome);
        }

        await host.ExecuteAsync(accepted.OperationId);

        Assert.Empty(host.Runtime.Calls);
        Assert.Equal(ServerOperationStatus.Running, (await host.OperationAsync(accepted.OperationId)).Status);
    }

    [Fact]
    public async Task RepeatedCreateRequestWithTheSameKeyReturnsTheSameOperation()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        var request = ServerLifecycleHost.CreateRequest(versionId, idempotencyKey: "submit-12345678");

        var first = await host.CreateServerAsync(versionId, request: request);
        var second = await host.CreateServerAsync(versionId, request: request);

        Assert.Equal(first.OperationId, second.OperationId);
        Assert.Equal(first.ServerId, second.ServerId);
        await using var scope = host.CreateScope();
        Assert.Single(await scope.ServiceProvider.GetRequiredService<PlayViaDbContext>().ServerInstances.ToListAsync());
    }

    [Fact]
    public async Task ConflictingOperationsAreRejectedByTheBackend()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        var accepted = await host.CreateServerAsync(versionId);

        // Creation is still pending: nothing else may run on the instance.
        foreach (var type in new[] { ServerOperationType.Start, ServerOperationType.Stop, ServerOperationType.Delete })
        {
            var rejected = await Assert.ThrowsAsync<ServerRequestException>(
                () => host.RequestAsync(accepted.ServerId, type));
            Assert.Equal(ServerRequestFailureKind.Conflict, rejected.Kind);
            Assert.Equal("operation_in_progress", rejected.ErrorCode);
        }

        await host.ExecuteAsync(accepted.OperationId);
        var running = await Assert.ThrowsAsync<ServerRequestException>(
            () => host.RequestAsync(accepted.ServerId, ServerOperationType.Start));
        Assert.Equal("server_already_running", running.ErrorCode);

        var stop = await host.RequestAsync(accepted.ServerId, ServerOperationType.Stop);
        var secondStop = await Assert.ThrowsAsync<ServerRequestException>(
            () => host.RequestAsync(accepted.ServerId, ServerOperationType.Stop));
        Assert.Equal("operation_in_progress", secondStop.ErrorCode);
        Assert.Equal(ServerDesiredState.Stopped, (await host.InstanceAsync(accepted.ServerId)).DesiredState);

        await host.ExecuteAsync(stop.OperationId);
        var stopped = await Assert.ThrowsAsync<ServerRequestException>(
            () => host.RequestAsync(accepted.ServerId, ServerOperationType.Stop));
        Assert.Equal("server_already_stopped", stopped.ErrorCode);
    }

    [Fact]
    public async Task RepeatedOperationKeyReturnsTheSameOperationAndRejectsADifferentCommand()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        var server = await host.CreateRunningServerAsync(versionId);

        var first = await host.RequestAsync(server.ServerId, ServerOperationType.Stop, idempotencyKey: "stop-key-0001");
        var repeated = await host.RequestAsync(server.ServerId, ServerOperationType.Stop, idempotencyKey: "stop-key-0001");
        Assert.Equal(first.OperationId, repeated.OperationId);

        var conflict = await Assert.ThrowsAsync<ServerRequestException>(
            () => host.RequestAsync(server.ServerId, ServerOperationType.Delete, idempotencyKey: "stop-key-0001"));
        Assert.Equal("idempotency_key_conflict", conflict.ErrorCode);
    }

    [Fact]
    public async Task StopAndStartFollowTheLifecycleAndTrackUptime()
    {
        var recorder = new StageRecorder();
        await using var host = CreateHost(recorder);
        var versionId = await host.PublishVersionAsync();
        var server = await host.CreateRunningServerAsync(versionId);
        recorder.Stages.Clear();

        var stop = await host.RequestAsync(server.ServerId, ServerOperationType.Stop);
        await host.ExecuteAsync(stop.OperationId);

        Assert.Equal(
            [
                ServerOperationStage.ValidatingRequest,
                ServerOperationStage.StoppingServer,
                ServerOperationStage.VerifyingRuntime,
                ServerOperationStage.Completed
            ],
            recorder.Stages);
        var stopped = await host.InstanceAsync(server.ServerId);
        Assert.Equal(ServerRuntimeState.Stopped, stopped.RuntimeState);
        Assert.Null(stopped.RunningSince);

        var start = await host.RequestAsync(server.ServerId, ServerOperationType.Start);
        await host.ExecuteAsync(start.OperationId);

        var started = await host.InstanceAsync(server.ServerId);
        Assert.Equal(ServerRuntimeState.Running, started.RuntimeState);
        Assert.NotNull(started.RunningSince);
        Assert.Equal(ServerOperationStatus.Succeeded, (await host.OperationAsync(start.OperationId)).Status);
    }

    [Fact]
    public async Task RuntimeFailureDuringCreationIsClassifiedSafelyAndCleanedUp()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        host.Runtime.CreateFailure = new ContainerRuntimeException(
            ContainerFailureKind.StartFailed,
            "The deployment could not be created: Error response from daemon at /var/lib/docker with password=hunter2");
        var accepted = await host.CreateServerAsync(versionId);

        await host.ExecuteAsync(accepted.OperationId);

        var operation = await host.OperationAsync(accepted.OperationId);
        Assert.Equal(ServerOperationStatus.Failed, operation.Status);
        Assert.Equal(ServerOperationStage.CreatingContainer, operation.Stage);
        Assert.Equal("creating_container", operation.StageCode);
        Assert.Equal("container_create_failed", operation.ErrorCode);
        Assert.DoesNotContain("daemon", operation.ErrorMessage);
        Assert.DoesNotContain("hunter2", operation.ErrorMessage);
        Assert.DoesNotContain("/var/lib", operation.ErrorMessage);
        Assert.Empty(Issues(operation.IssuesJson));

        // The failed creation removed what it had started to create.
        var instance = await host.InstanceAsync(accepted.ServerId);
        Assert.Equal(ServerRuntimeState.Failed, instance.RuntimeState);
        Assert.Null(instance.RuntimeId);
        Assert.Contains("remove", host.Runtime.Calls);
        Assert.False(Directory.Exists(Path.Combine(host.ServerDirectory, accepted.ServerId.ToString("N"))));
    }

    [Fact]
    public async Task UnavailableRuntimeAndReadinessTimeoutHaveTheirOwnCodes()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();

        host.Runtime.CreateFailure = new ContainerRuntimeException(ContainerFailureKind.RuntimeUnavailable, "docker missing");
        var unavailable = await host.CreateServerAsync(versionId);
        await host.ExecuteAsync(unavailable.OperationId);
        Assert.Equal("container_runtime_unavailable", (await host.OperationAsync(unavailable.OperationId)).ErrorCode);

        host.Runtime.CreateFailure = null;
        host.Runtime.ReadinessFailure = new ContainerRuntimeException(ContainerFailureKind.NotReady, "probe timed out");
        var notReady = await host.CreateServerAsync(versionId);
        await host.ExecuteAsync(notReady.OperationId);
        var operation = await host.OperationAsync(notReady.OperationId);
        Assert.Equal("server_not_ready", operation.ErrorCode);
        Assert.Equal(ServerOperationStage.VerifyingRuntime, operation.Stage);
        Assert.Contains("did not start accepting connections", operation.ErrorMessage);
        Assert.Equal(ServerRuntimeState.Failed, (await host.InstanceAsync(notReady.ServerId)).RuntimeState);
    }

    [Fact]
    public async Task CleanupFailureIsAddedWithoutReplacingThePrimaryError()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        host.Runtime.ReadinessFailure = new ContainerRuntimeException(ContainerFailureKind.NotReady, "not ready");
        host.Runtime.RemoveFailure = new ContainerRuntimeException(ContainerFailureKind.CleanupFailed, "down failed");
        var accepted = await host.CreateServerAsync(versionId);

        await host.ExecuteAsync(accepted.OperationId);

        var operation = await host.OperationAsync(accepted.OperationId);
        Assert.Equal("server_not_ready", operation.ErrorCode);
        var issue = Assert.Single(Issues(operation.IssuesJson));
        Assert.Equal("cleanup_failed", issue.Code);
        var instance = await host.InstanceAsync(accepted.ServerId);
        Assert.Equal(ServerRuntimeState.Failed, instance.RuntimeState);
        // The handle is kept so that deleting the server can retry the cleanup.
        Assert.NotNull(instance.RuntimeId);

        host.Runtime.RemoveFailure = null;
        var delete = await host.RequestAsync(accepted.ServerId, ServerOperationType.Delete);
        await host.ExecuteAsync(delete.OperationId);
        Assert.NotNull((await host.InstanceAsync(accepted.ServerId)).DeletedAt);
    }

    [Fact]
    public async Task FailedStopRecordsThatTheServerIsStillRunningAndKeepsItsUptime()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        var server = await host.CreateRunningServerAsync(versionId);
        var runningSince = (await host.InstanceAsync(server.ServerId)).RunningSince;
        host.Runtime.StopLeavesRunning = true;

        var stop = await host.RequestAsync(server.ServerId, ServerOperationType.Stop);
        await host.ExecuteAsync(stop.OperationId);

        var operation = await host.OperationAsync(stop.OperationId);
        Assert.Equal("server_stop_failed", operation.ErrorCode);
        Assert.Equal(ServerOperationStage.VerifyingRuntime, operation.Stage);
        var instance = await host.InstanceAsync(server.ServerId);
        Assert.Equal(ServerRuntimeState.Running, instance.RuntimeState);
        Assert.Equal(runningSince, instance.RunningSince);
    }

    [Fact]
    public async Task DeleteRemovesRuntimeResourcesAndHidesTheServer()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        var server = await host.CreateRunningServerAsync(versionId);

        var delete = await host.RequestAsync(server.ServerId, ServerOperationType.Delete);
        Assert.Equal(ServerDesiredState.Deleted, (await host.InstanceAsync(server.ServerId)).DesiredState);
        await host.ExecuteAsync(delete.OperationId);

        var instance = await host.InstanceAsync(server.ServerId);
        Assert.Equal(ServerRuntimeState.Deleted, instance.RuntimeState);
        Assert.NotNull(instance.DeletedAt);
        Assert.Null(instance.RuntimeId);
        Assert.Contains("remove", host.Runtime.Calls);
        Assert.Empty(host.Runtime.Deployments);
        Assert.False(Directory.Exists(Path.Combine(host.ServerDirectory, server.ServerId.ToString("N"))));
        Assert.Empty((await host.OverviewAsync()).Servers);

        var again = await Assert.ThrowsAsync<ServerRequestException>(
            () => host.RequestAsync(server.ServerId, ServerOperationType.Delete));
        Assert.Equal(ServerRequestFailureKind.NotFound, again.Kind);
    }

    [Fact]
    public async Task CancellationFailsTheOperationAndRemovesThePartialServer()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        using var cancellation = new CancellationTokenSource();
        host.Runtime.OnWait = async token =>
        {
            await cancellation.CancelAsync();
            token.ThrowIfCancellationRequested();
        };
        var accepted = await host.CreateServerAsync(versionId);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.ExecuteAsync(accepted.OperationId, cancellation.Token));

        var operation = await host.OperationAsync(accepted.OperationId);
        Assert.Equal(ServerOperationStatus.Cancelled, operation.Status);
        Assert.Equal("operation_cancelled", operation.ErrorCode);
        Assert.Contains("remove", host.Runtime.Calls);
    }

    [Fact]
    public async Task UnsupportedOrDisabledHostingModesAreRejectedBeforeAnythingIsSaved()
    {
        await using var host = CreateHost(testHostingEnabled: false);
        var versionId = await host.PublishVersionAsync();

        foreach (var mode in new[] { HostingMode.Local, HostingMode.Byoc, HostingMode.PlayViaHosted, HostingMode.Test })
        {
            var rejected = await Assert.ThrowsAsync<ServerRequestException>(
                () => host.CreateServerAsync(versionId, request: ServerLifecycleHost.CreateRequest(versionId, mode: mode)));
            Assert.Equal("hosting_mode_unavailable", rejected.ErrorCode);
            Assert.Equal(ServerRequestFailureKind.Validation, rejected.Kind);
        }

        await using var scope = host.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<PlayViaDbContext>().ServerInstances.ToListAsync());
        Assert.Empty(host.Dispatcher.Dispatched);
    }

    [Fact]
    public async Task InvalidConfigurationAndUnavailableVersionsAreRejectedWithSafeIssues()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();

        var invalid = await Assert.ThrowsAsync<ServerRequestException>(() => host.CreateServerAsync(
            versionId,
            request: ServerLifecycleHost.CreateRequest(
                versionId,
                configuration: new Dictionary<string, JsonElement>
                {
                    ["server-name"] = JsonSerializer.SerializeToElement("x"),
                    ["unknown"] = JsonSerializer.SerializeToElement(1)
                })));
        Assert.Equal("configuration_invalid", invalid.ErrorCode);
        Assert.Contains(invalid.Issues, issue => issue.Property == "configuration.server-name");
        Assert.Contains(invalid.Issues, issue => issue.Code == "config_unknown_field");
        Assert.DoesNotContain(invalid.Issues, issue => issue.Message.Contains("smoke", StringComparison.OrdinalIgnoreCase));

        var missing = await Assert.ThrowsAsync<ServerRequestException>(
            () => host.CreateServerAsync(Guid.NewGuid(), request: ServerLifecycleHost.CreateRequest(Guid.NewGuid())));
        Assert.Equal("version_unavailable", missing.ErrorCode);

        var unnamed = await Assert.ThrowsAsync<ServerRequestException>(
            () => host.CreateServerAsync(versionId, request: ServerLifecycleHost.CreateRequest(versionId, name: "  ")));
        Assert.Equal("request_invalid", unnamed.ErrorCode);
    }

    [Fact]
    public async Task VersionThatBecameUnavailableAfterAcceptanceFailsAtValidation()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        var accepted = await host.CreateServerAsync(versionId);
        await using (var scope = host.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
            var version = await database.ServerDefinitionVersions.SingleAsync(item => item.Id == versionId);
            version.ResolvedManifestJson = "not json";
            await database.SaveChangesAsync();
        }

        await host.ExecuteAsync(accepted.OperationId);

        var operation = await host.OperationAsync(accepted.OperationId);
        Assert.Equal("version_unavailable", operation.ErrorCode);
        Assert.Equal(ServerOperationStage.ResolvingVersion, operation.Stage);
        Assert.DoesNotContain("create", host.Runtime.Calls);
        Assert.Equal(ServerRuntimeState.Failed, (await host.InstanceAsync(accepted.ServerId)).RuntimeState);
    }

    [Fact]
    public async Task OtherUsersCannotOperateOnOrSeeAServer()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        var server = await host.CreateRunningServerAsync(versionId);

        foreach (var type in new[] { ServerOperationType.Start, ServerOperationType.Stop, ServerOperationType.Delete })
        {
            var rejected = await Assert.ThrowsAsync<ServerRequestException>(
                () => host.RequestAsync(server.ServerId, type, ServerLifecycleHost.OtherOwner));
            Assert.Equal(ServerRequestFailureKind.NotFound, rejected.Kind);
        }

        Assert.Empty((await host.OverviewAsync(ServerLifecycleHost.OtherOwner)).Servers);
        await using var scope = host.CreateScope();
        Assert.Null(await scope.ServiceProvider.GetRequiredService<IMyServersService>()
            .GetServerAsync(ServerLifecycleHost.OtherOwner, server.ServerId, default));
    }

    [Fact]
    public async Task FailedDispatchKeepsTheOperationForRecovery()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        host.Dispatcher.Fail = true;

        var accepted = await host.CreateServerAsync(versionId);

        Assert.Equal(ServerOperationStatus.Pending, accepted.Status);
        host.Dispatcher.Fail = false;
        host.Clock.Now = DateTimeOffset.UtcNow.AddMinutes(5);
        await using (var scope = host.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IServerOperationRecoveryJob>().ExecuteAsync(default);
        }

        Assert.Contains(accepted.OperationId, host.Dispatcher.Dispatched);
    }

    [Fact]
    public async Task RecoveryFinishesStaleRunningWorkAsInterruptedWithoutRepeatingIt()
    {
        await using var host = CreateHost();
        var versionId = await host.PublishVersionAsync();
        var server = await host.CreateRunningServerAsync(versionId);
        var stop = await host.RequestAsync(server.ServerId, ServerOperationType.Stop);
        await using (var scope = host.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IServerLifecycleRepository>()
                .ClaimAsync(stop.OperationId, DateTimeOffset.UtcNow, default);
        }

        host.Runtime.Calls.Clear();
        host.Clock.Now = DateTimeOffset.UtcNow.AddHours(1);
        await using (var scope = host.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IServerOperationRecoveryJob>().ExecuteAsync(default);
        }

        var operation = await host.OperationAsync(stop.OperationId);
        Assert.Equal(ServerOperationStatus.Failed, operation.Status);
        Assert.Equal("operation_interrupted", operation.ErrorCode);
        Assert.DoesNotContain("stop", host.Runtime.Calls);
        // The actual state was observed again: the container is still running.
        Assert.Equal(ServerRuntimeState.Running, (await host.InstanceAsync(server.ServerId)).RuntimeState);
    }
}
