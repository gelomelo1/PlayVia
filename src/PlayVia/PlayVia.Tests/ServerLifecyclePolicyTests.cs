using PlayVia.Application.Dtos.Servers;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Domain.Validations;

namespace PlayVia.Tests;

public sealed class ServerLifecyclePolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 25, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(ServerRuntimeState.Unknown, ServerRuntimeState.Provisioning)]
    [InlineData(ServerRuntimeState.Provisioning, ServerRuntimeState.Stopped)]
    [InlineData(ServerRuntimeState.Stopped, ServerRuntimeState.Starting)]
    [InlineData(ServerRuntimeState.Starting, ServerRuntimeState.Running)]
    [InlineData(ServerRuntimeState.Running, ServerRuntimeState.Stopping)]
    [InlineData(ServerRuntimeState.Stopping, ServerRuntimeState.Stopped)]
    [InlineData(ServerRuntimeState.Stopping, ServerRuntimeState.Running)]
    [InlineData(ServerRuntimeState.Running, ServerRuntimeState.Deleting)]
    [InlineData(ServerRuntimeState.Deleting, ServerRuntimeState.Deleted)]
    [InlineData(ServerRuntimeState.Failed, ServerRuntimeState.Starting)]
    [InlineData(ServerRuntimeState.Running, ServerRuntimeState.Unknown)]
    [InlineData(ServerRuntimeState.Running, ServerRuntimeState.Running)]
    public void AllowsLifecycleProgressions(ServerRuntimeState from, ServerRuntimeState to) =>
        Assert.True(ServerLifecyclePolicy.IsValidTransition(from, to));

    [Theory]
    [InlineData(ServerRuntimeState.Stopped, ServerRuntimeState.Running)]
    [InlineData(ServerRuntimeState.Provisioning, ServerRuntimeState.Running)]
    [InlineData(ServerRuntimeState.Running, ServerRuntimeState.Deleted)]
    [InlineData(ServerRuntimeState.Deleted, ServerRuntimeState.Starting)]
    [InlineData(ServerRuntimeState.Deleting, ServerRuntimeState.Running)]
    public void RejectsInvalidTransitions(ServerRuntimeState from, ServerRuntimeState to)
    {
        Assert.False(ServerLifecyclePolicy.IsValidTransition(from, to));
        var instance = new ServerInstance { RuntimeState = from };
        Assert.Throws<InvalidOperationException>(() => ServerLifecyclePolicy.TransitionRuntime(instance, to, Now));
        Assert.Equal(from, instance.RuntimeState);
    }

    [Fact]
    public void RunningSinceFollowsTheVerifiedRuntimeState()
    {
        var instance = new ServerInstance { RuntimeState = ServerRuntimeState.Stopped };
        ServerLifecyclePolicy.TransitionRuntime(instance, ServerRuntimeState.Starting, Now);
        Assert.Null(instance.RunningSince);

        ServerLifecyclePolicy.TransitionRuntime(instance, ServerRuntimeState.Running, Now);
        Assert.Equal(Now, instance.RunningSince);

        // Still running while a stop is unconfirmed, and after a failed stop.
        ServerLifecyclePolicy.TransitionRuntime(instance, ServerRuntimeState.Stopping, Now.AddHours(1));
        ServerLifecyclePolicy.TransitionRuntime(instance, ServerRuntimeState.Running, Now.AddHours(1));
        Assert.Equal(Now, instance.RunningSince);

        ServerLifecyclePolicy.TransitionRuntime(instance, ServerRuntimeState.Unknown, Now.AddHours(2));
        Assert.Null(instance.RunningSince);
    }

    [Fact]
    public void RejectsOperationsThatConflictWithTheCurrentState()
    {
        var running = new ServerInstance { RuntimeState = ServerRuntimeState.Running, RuntimeId = "r" };
        Assert.Equal("server_already_running", ServerLifecyclePolicy.GetRejection(running, ServerOperationType.Start, false));
        Assert.Null(ServerLifecyclePolicy.GetRejection(running, ServerOperationType.Stop, false));
        Assert.Equal("operation_in_progress", ServerLifecyclePolicy.GetRejection(running, ServerOperationType.Stop, true));
        Assert.Equal("server_already_created", ServerLifecyclePolicy.GetRejection(running, ServerOperationType.Create, false));
        Assert.Null(ServerLifecyclePolicy.GetRejection(running, ServerOperationType.UpdateConfiguration, false));
        Assert.Null(ServerLifecyclePolicy.GetRejection(running, ServerOperationType.Restart, false));
        Assert.Equal("operation_in_progress", ServerLifecyclePolicy.GetRejection(running, ServerOperationType.ManageMods, true));

        var stopped = new ServerInstance { RuntimeState = ServerRuntimeState.Stopped, RuntimeId = "r" };
        Assert.Equal("server_already_stopped", ServerLifecyclePolicy.GetRejection(stopped, ServerOperationType.Stop, false));
        Assert.Null(ServerLifecyclePolicy.GetRejection(stopped, ServerOperationType.Start, false));
        Assert.Equal("server_not_running", ServerLifecyclePolicy.GetRejection(stopped, ServerOperationType.Restart, false));
        // File changes need provisioned storage but not a running server.
        Assert.Null(ServerLifecyclePolicy.GetRejection(stopped, ServerOperationType.ManageWorlds, false));
        Assert.Equal("server_not_provisioned", ServerLifecyclePolicy.GetRejection(
            new ServerInstance { RuntimeState = ServerRuntimeState.Failed }, ServerOperationType.ManageMods, false));

        var failedCreate = new ServerInstance { RuntimeState = ServerRuntimeState.Failed };
        Assert.Equal("server_not_provisioned", ServerLifecyclePolicy.GetRejection(failedCreate, ServerOperationType.Start, false));
        Assert.Null(ServerLifecyclePolicy.GetRejection(failedCreate, ServerOperationType.Delete, false));

        var deleting = new ServerInstance { DesiredState = ServerDesiredState.Deleted, RuntimeState = ServerRuntimeState.Failed, RuntimeId = "r" };
        Assert.Equal("server_deleting", ServerLifecyclePolicy.GetRejection(deleting, ServerOperationType.Start, false));
        Assert.Null(ServerLifecyclePolicy.GetRejection(deleting, ServerOperationType.Delete, false));

        var deleted = new ServerInstance { DeletedAt = Now, RuntimeState = ServerRuntimeState.Deleted };
        Assert.Equal("server_deleted", ServerLifecyclePolicy.GetRejection(deleted, ServerOperationType.Delete, false));
    }

    [Fact]
    public void StepsReportCompletedActiveFailedAndPendingStages()
    {
        var running = ServerOperationStages.Steps(
            ServerOperationType.Create, ServerOperationStatus.Running, ServerOperationStage.CreatingContainer);
        Assert.Equal(7, running.Count);
        Assert.Equal(
            [
                ServerOperationStepState.Completed, ServerOperationStepState.Completed, ServerOperationStepState.Completed,
                ServerOperationStepState.Completed, ServerOperationStepState.Active, ServerOperationStepState.Pending,
                ServerOperationStepState.Pending
            ],
            running.Select(step => step.State));

        var failed = ServerOperationStages.Steps(
            ServerOperationType.Stop, ServerOperationStatus.Failed, ServerOperationStage.StoppingServer);
        Assert.Equal(
            [ServerOperationStepState.Completed, ServerOperationStepState.Failed, ServerOperationStepState.Pending],
            failed.Select(step => step.State));
        Assert.Equal("Confirm shutdown", failed[2].Label);

        var succeeded = ServerOperationStages.Steps(
            ServerOperationType.Delete, ServerOperationStatus.Succeeded, ServerOperationStage.Completed);
        Assert.All(succeeded, step => Assert.Equal(ServerOperationStepState.Completed, step.State));

        foreach (var stage in Enum.GetValues<ServerOperationStage>())
        {
            Assert.False(string.IsNullOrWhiteSpace(ServerOperationStages.Code(stage)));
            Assert.False(string.IsNullOrWhiteSpace(ServerOperationStages.Message(ServerOperationType.Create, stage)));
        }
    }
}
