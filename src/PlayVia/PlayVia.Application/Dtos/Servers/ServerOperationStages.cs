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
            ]
        };

    public static bool IsSupported(ServerOperationType type) => Plans.ContainsKey(type);

    public static IReadOnlyList<ServerOperationStage> Plan(ServerOperationType type) =>
        Plans.TryGetValue(type, out var plan) ? plan : [];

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
        ServerOperationStage.StartingServer => "Start server",
        ServerOperationStage.StoppingServer => "Stop server",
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
        ServerOperationStage.StartingServer => "Starting the server.",
        ServerOperationStage.StoppingServer => "Stopping the server.",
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
            _ => "The operation completed."
        },
        ServerOperationStage.Failed => "The operation failed.",
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    public static IReadOnlyList<ServerOperationStepDto> Steps(
        ServerOperationType type,
        ServerOperationStatus status,
        ServerOperationStage stage)
    {
        var plan = Plan(type);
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
