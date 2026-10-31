using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Servers;

// Stable stage codes, the ordered stages each operation type runs through, and
// safe, user-facing descriptions. The backend is the single source of truth
// for operation progress; the frontend renders these values as they are.
public static class ServerOperationStages
{
    private static readonly IReadOnlyDictionary<ServerOperationType, ServerOperationStage[]> Plans =
        new Dictionary<ServerOperationType, ServerOperationStage[]>
        {
            [ServerOperationType.Create] =
            [
                ServerOperationStage.ValidatingRequest,
                ServerOperationStage.ResolvingVersion,
                ServerOperationStage.PreparingArtifacts,
                ServerOperationStage.ApplyingConfiguration,
                ServerOperationStage.CreatingContainer,
                ServerOperationStage.StartingServer,
                ServerOperationStage.VerifyingRuntime
            ],
            [ServerOperationType.Start] =
            [
                ServerOperationStage.ValidatingRequest,
                ServerOperationStage.StartingServer,
                ServerOperationStage.VerifyingRuntime
            ],
            [ServerOperationType.Stop] =
            [
                ServerOperationStage.ValidatingRequest,
                ServerOperationStage.StoppingServer,
                ServerOperationStage.VerifyingRuntime
            ],
            [ServerOperationType.Delete] =
            [
                ServerOperationStage.ValidatingRequest,
                ServerOperationStage.RemovingResources,
                ServerOperationStage.VerifyingRuntime
            ],
            [ServerOperationType.StartMaintenance] =
            [
                ServerOperationStage.ValidatingRequest,
                ServerOperationStage.StartingServer
            ],
            [ServerOperationType.StopMaintenance] =
            [
                ServerOperationStage.ValidatingRequest,
                ServerOperationStage.StoppingServer
            ]
        };

    public static bool IsSupported(ServerOperationType type) =>
        Plans.ContainsKey(type) || type is ServerOperationType.Restart or ServerOperationType.UpdateConfiguration
            or ServerOperationType.ManageMods or ServerOperationType.ManageWorlds or ServerOperationType.UpdateMotd;

    // The stages an operation runs through; optional steps (countdown, mock
    // backup) appear only when the accepted payload requests them.
    public static IReadOnlyList<ServerOperationStage> Plan(ServerOperationType type, ServerOperationPayload? payload = null)
    {
        payload ??= new ServerOperationPayload();
        ServerOperationStage[] warning = payload.WarnPlayers ? [ServerOperationStage.WarningPlayers] : [];
        ServerOperationStage[] backup = payload.Backup ? [ServerOperationStage.CreatingBackup] : [];
        return type switch
        {
            ServerOperationType.Stop =>
            [
                ServerOperationStage.ValidatingRequest, .. warning, ServerOperationStage.StoppingServer,
                ServerOperationStage.VerifyingRuntime
            ],
            ServerOperationType.Restart =>
            [
                ServerOperationStage.ValidatingRequest, .. warning, ServerOperationStage.StoppingServer,
                ServerOperationStage.StartingServer, ServerOperationStage.VerifyingRuntime
            ],
            ServerOperationType.UpdateConfiguration =>
            [
                ServerOperationStage.ValidatingRequest, .. warning, .. backup, ServerOperationStage.StoppingServer,
                ServerOperationStage.PreparingArtifacts, ServerOperationStage.ApplyingConfiguration,
                ServerOperationStage.CreatingContainer, ServerOperationStage.StartingServer,
                ServerOperationStage.VerifyingRuntime
            ],
            ServerOperationType.ManageMods or ServerOperationType.ManageWorlds when payload.Action is ContentAction.Upload or ContentAction.Delete =>
            [
                ServerOperationStage.ValidatingRequest, ServerOperationStage.ApplyingFileChanges
            ],
            ServerOperationType.ManageMods or ServerOperationType.ManageWorlds =>
            [
                ServerOperationStage.ValidatingRequest, .. warning, .. backup, ServerOperationStage.StoppingServer,
                ServerOperationStage.ApplyingFileChanges, ServerOperationStage.StartingServer,
                ServerOperationStage.VerifyingRuntime
            ],
            ServerOperationType.UpdateMotd =>
            [
                ServerOperationStage.ValidatingRequest, .. warning, ServerOperationStage.StoppingServer,
                ServerOperationStage.ApplyingFileChanges, ServerOperationStage.StartingServer,
                ServerOperationStage.VerifyingRuntime
            ],
            _ => Plans.TryGetValue(type, out var plan) ? plan : []
        };
    }

    public static string Code(ServerOperationStage stage) => stage switch
    {
        ServerOperationStage.Queued => "queued",
        ServerOperationStage.ValidatingRequest => "validating_request",
        ServerOperationStage.ResolvingVersion => "resolving_version",
        ServerOperationStage.PreparingArtifacts => "preparing_artifacts",
        ServerOperationStage.ApplyingConfiguration => "applying_configuration",
        ServerOperationStage.CreatingContainer => "creating_container",
        ServerOperationStage.StartingServer => "starting_server",
        ServerOperationStage.StoppingServer => "stopping_server",
        ServerOperationStage.RemovingResources => "removing_resources",
        ServerOperationStage.VerifyingRuntime => "verifying_runtime",
        ServerOperationStage.Completed => "completed",
        ServerOperationStage.Failed => "failed",
        ServerOperationStage.CreatingBackup => "creating_backup",
        ServerOperationStage.WarningPlayers => "warning_players",
        ServerOperationStage.ApplyingFileChanges => "applying_file_changes",
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    // Short step label for progress lists.
    public static string Label(ServerOperationType type, ServerOperationStage stage) => stage switch
    {
        ServerOperationStage.Queued => "Queued",
        ServerOperationStage.ValidatingRequest => type == ServerOperationType.Create
            ? "Validate configuration"
            : "Check server state",
        ServerOperationStage.ResolvingVersion => "Resolve version",
        ServerOperationStage.PreparingArtifacts => "Prepare server files",
        ServerOperationStage.ApplyingConfiguration => "Apply configuration",
        ServerOperationStage.CreatingContainer => "Create container",
        ServerOperationStage.StartingServer => type switch
        {
            ServerOperationType.Create or ServerOperationType.Start or ServerOperationType.Restart => "Start server",
            ServerOperationType.StartMaintenance => "Start the maintenance container",
            _ => "Start server again (if it was running)"
        },
        ServerOperationStage.StoppingServer => type switch
        {
            ServerOperationType.Stop or ServerOperationType.Restart => "Stop server",
            ServerOperationType.StopMaintenance => "Remove the maintenance container",
            _ => "Stop server (if running)"
        },
        ServerOperationStage.CreatingBackup => "Record backup (mock)",
        ServerOperationStage.WarningPlayers => "Warn players (5-minute countdown)",
        ServerOperationStage.ApplyingFileChanges => type switch
        {
            ServerOperationType.ManageWorlds => "Change world files",
            ServerOperationType.UpdateMotd => "Write the MOTD to the configuration file",
            _ => "Change mod files"
        },
        ServerOperationStage.RemovingResources => "Remove server resources",
        ServerOperationStage.VerifyingRuntime => type switch
        {
            ServerOperationType.Stop => "Confirm shutdown",
            ServerOperationType.Delete => "Confirm removal",
            _ => "Wait until ready"
        },
        ServerOperationStage.Completed => "Completed",
        ServerOperationStage.Failed => "Failed",
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    // Clear description of what is happening right now.
    public static string Message(ServerOperationType type, ServerOperationStage stage) => stage switch
    {
        ServerOperationStage.Queued => type switch
        {
            ServerOperationType.Create => "Server creation is queued and will begin shortly.",
            ServerOperationType.Start => "The start request is queued.",
            ServerOperationType.Stop => "The stop request is queued.",
            ServerOperationType.Delete => "The delete request is queued.",
            ServerOperationType.Restart => "The restart request is queued.",
            ServerOperationType.UpdateConfiguration => "The configuration change is queued.",
            ServerOperationType.ManageMods => "The mod change is queued.",
            ServerOperationType.ManageWorlds => "The world change is queued.",
            ServerOperationType.UpdateMotd => "The MOTD change is queued.",
            ServerOperationType.StartMaintenance => "Maintenance mode is queued.",
            ServerOperationType.StopMaintenance => "Ending maintenance mode is queued.",
            _ => "The operation is queued."
        },
        ServerOperationStage.ValidatingRequest => type == ServerOperationType.Create
            ? "Validating the server configuration."
            : "Checking the server's current state.",
        ServerOperationStage.ResolvingVersion => "Resolving the selected server definition version.",
        ServerOperationStage.PreparingArtifacts => "Preparing and verifying the server files.",
        ServerOperationStage.ApplyingConfiguration => "Applying your configuration to the server files.",
        ServerOperationStage.CreatingContainer =>
            "Creating the server container. Downloading the game image can take a few minutes.",
        ServerOperationStage.StartingServer => type == ServerOperationType.StartMaintenance
            ? "Starting the server's container without the game."
            : "Starting the server.",
        ServerOperationStage.StoppingServer => type == ServerOperationType.StopMaintenance
            ? "Removing the maintenance container."
            : "Stopping the server.",
        ServerOperationStage.CreatingBackup =>
            "Recording a mock backup. Backups are not implemented yet: no data is copied.",
        ServerOperationStage.WarningPlayers =>
            "Warning players in game. The server stops at the scheduled time unless you cancel.",
        ServerOperationStage.ApplyingFileChanges => "Changing files in the server's persistent storage.",
        ServerOperationStage.RemovingResources => "Removing the server and its data.",
        ServerOperationStage.VerifyingRuntime => type switch
        {
            ServerOperationType.Stop => "Confirming that the server has stopped.",
            ServerOperationType.Delete => "Confirming that the server resources were removed.",
            _ => "Waiting for the server to accept connections. The first start can take several minutes."
        },
        ServerOperationStage.Completed => type switch
        {
            ServerOperationType.Create => "The server was created and is running.",
            ServerOperationType.Start => "The server is running.",
            ServerOperationType.Stop => "The server was stopped.",
            ServerOperationType.Delete => "The server was deleted.",
            ServerOperationType.Restart => "The server was restarted and is running.",
            ServerOperationType.UpdateConfiguration => "The configuration was applied to the recreated container.",
            ServerOperationType.ManageMods => "The mod change was applied.",
            ServerOperationType.ManageWorlds => "The world change was applied.",
            ServerOperationType.UpdateMotd => "The MOTD was changed.",
            ServerOperationType.StartMaintenance =>
                "Maintenance mode is on: the terminal and the file manager work without the game running.",
            ServerOperationType.StopMaintenance => "Maintenance mode ended. The server is stopped.",
            _ => "The operation completed."
        },
        ServerOperationStage.Failed => "The operation failed.",
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    public static IReadOnlyList<ServerOperationStepDto> Steps(
        ServerOperationType type,
        ServerOperationStatus status,
        ServerOperationStage stage,
        ServerOperationPayload? payload = null)
    {
        var plan = Plan(type, payload);
        var current = stage == ServerOperationStage.Queued ? -1 : IndexOf(plan, stage);
        return plan.Select((item, index) => new ServerOperationStepDto(
            item,
            Code(item),
            Label(type, item),
            status switch
            {
                ServerOperationStatus.Succeeded => ServerOperationStepState.Completed,
                _ when index < current => ServerOperationStepState.Completed,
                ServerOperationStatus.Failed or ServerOperationStatus.Cancelled when index == current =>
                    ServerOperationStepState.Failed,
                ServerOperationStatus.Running or ServerOperationStatus.Pending when index == current =>
                    ServerOperationStepState.Active,
                _ => ServerOperationStepState.Pending
            })).ToArray();
    }

    private static int IndexOf(IReadOnlyList<ServerOperationStage> plan, ServerOperationStage stage)
    {
        for (var index = 0; index < plan.Count; index++)
        {
            if (plan[index] == stage)
            {
                return index;
            }
        }

        return -1;
    }
}
