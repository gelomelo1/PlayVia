using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;

namespace PlayVia.Domain.Validations;

// Lifecycle invariants of a server instance: which operations may be accepted
// in its current state and which observed runtime-state changes are allowed.
// Desired state (intent), runtime state (observation) and an active operation
// (work in progress) stay separate concepts.
public static class ServerLifecyclePolicy
{
    private static readonly Dictionary<ServerRuntimeState, ServerRuntimeState[]> Transitions = new()
    {
        [ServerRuntimeState.Unknown] =
        [
            ServerRuntimeState.Provisioning, ServerRuntimeState.Stopped, ServerRuntimeState.Starting,
            ServerRuntimeState.Running, ServerRuntimeState.Stopping, ServerRuntimeState.Failed,
            ServerRuntimeState.Deleting
        ],
        [ServerRuntimeState.Provisioning] =
        [
            ServerRuntimeState.Stopped, ServerRuntimeState.Starting, ServerRuntimeState.Failed,
            ServerRuntimeState.Deleting, ServerRuntimeState.Unknown
        ],
        [ServerRuntimeState.Stopped] =
        [
            ServerRuntimeState.Starting, ServerRuntimeState.Deleting, ServerRuntimeState.Failed,
            ServerRuntimeState.Unknown
        ],
        [ServerRuntimeState.Starting] =
        [
            ServerRuntimeState.Running, ServerRuntimeState.Stopped, ServerRuntimeState.Stopping,
            ServerRuntimeState.Failed, ServerRuntimeState.Unknown
        ],
        [ServerRuntimeState.Running] =
        [
            ServerRuntimeState.Stopping, ServerRuntimeState.Deleting, ServerRuntimeState.Failed,
            ServerRuntimeState.Unknown
        ],
        [ServerRuntimeState.Stopping] =
        [
            ServerRuntimeState.Stopped, ServerRuntimeState.Running, ServerRuntimeState.Failed,
            ServerRuntimeState.Unknown
        ],
        [ServerRuntimeState.Failed] =
        [
            ServerRuntimeState.Starting, ServerRuntimeState.Stopping, ServerRuntimeState.Stopped,
            ServerRuntimeState.Running, ServerRuntimeState.Deleting, ServerRuntimeState.Unknown
        ],
        [ServerRuntimeState.Deleting] =
        [
            ServerRuntimeState.Deleted, ServerRuntimeState.Failed, ServerRuntimeState.Unknown
        ],
        [ServerRuntimeState.Deleted] = []
    };

    public static bool IsValidTransition(ServerRuntimeState from, ServerRuntimeState to) =>
        from == to || Transitions.TryGetValue(from, out var targets) && targets.Contains(to);

    // Records an observed runtime state; throws when the change is not a
    // permitted lifecycle progression. Uptime tracking follows the state.
    public static void TransitionRuntime(
        ServerInstance instance,
        ServerRuntimeState to,
        DateTimeOffset observedAt)
    {
        ArgumentNullException.ThrowIfNull(instance);
        if (!IsValidTransition(instance.RuntimeState, to))
        {
            throw new InvalidOperationException(
                $"A server cannot move from runtime state {instance.RuntimeState} to {to}.");
        }

        // A stopping server is still running until shutdown is confirmed, so a
        // failed stop keeps its uptime.
        if (to == ServerRuntimeState.Running)
        {
            instance.RunningSince ??= observedAt;
        }
        else if (to != ServerRuntimeState.Stopping)
        {
            instance.RunningSince = null;
        }

        instance.RuntimeState = to;
    }

    // Returns null when an operation of the given type may be accepted, or a
    // stable rejection code. Callers must still guard against concurrent
    // acceptance (see the active-operation unique index).
    public static string? GetRejection(
        ServerInstance instance,
        ServerOperationType type,
        bool hasActiveOperation)
    {
        ArgumentNullException.ThrowIfNull(instance);
        if (instance.DeletedAt is not null || instance.RuntimeState == ServerRuntimeState.Deleted)
        {
            return "server_deleted";
        }

        if (instance.DesiredState == ServerDesiredState.Deleted && type != ServerOperationType.Delete)
        {
            return "server_deleting";
        }

        if (hasActiveOperation)
        {
            return "operation_in_progress";
        }

        var provisioned = !string.IsNullOrEmpty(instance.RuntimeId);
        return type switch
        {
            ServerOperationType.Create => "server_already_created",
            ServerOperationType.Start when !provisioned => "server_not_provisioned",
            ServerOperationType.Start when instance.RuntimeState == ServerRuntimeState.Running =>
                "server_already_running",
            ServerOperationType.Stop when !provisioned => "server_not_provisioned",
            ServerOperationType.Stop when instance.RuntimeState == ServerRuntimeState.Stopped =>
                "server_already_stopped",
            ServerOperationType.Restart when !provisioned => "server_not_provisioned",
            ServerOperationType.Restart when instance.RuntimeState != ServerRuntimeState.Running =>
                "server_not_running",
            ServerOperationType.UpdateConfiguration or ServerOperationType.ManageMods or ServerOperationType.ManageWorlds or
                ServerOperationType.UpdateMotd or ServerOperationType.StartMaintenance when !provisioned => "server_not_provisioned",
            // Maintenance replaces the game, so it starts only while the game is not running.
            ServerOperationType.StartMaintenance when instance.MaintenanceSince is not null => "maintenance_active",
            ServerOperationType.StartMaintenance when instance.RuntimeState is not (ServerRuntimeState.Stopped or ServerRuntimeState.Failed) =>
                "server_not_stopped",
            ServerOperationType.StopMaintenance when instance.MaintenanceSince is null => "maintenance_not_active",
            ServerOperationType.Start or ServerOperationType.Stop or ServerOperationType.Delete or
                ServerOperationType.Restart or ServerOperationType.UpdateConfiguration or
                ServerOperationType.ManageMods or ServerOperationType.ManageWorlds or ServerOperationType.UpdateMotd or
                ServerOperationType.StartMaintenance or ServerOperationType.StopMaintenance => null,
            _ => "operation_not_supported"
        };
    }
}
