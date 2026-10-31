using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Interfaces;

// Runtime-neutral container lifecycle. The first implementation uses local
// Docker Compose; it serves both temporary validation deployments and the
// long-lived deployments of Test-mode server instances.
public interface IContainerRuntime
{
    // Validates the package's Compose configuration against the security policy
    // and starts it as an isolated deployment. Throws ContainerRuntimeException.
    Task<ContainerDeployment> StartAsync(
        ContainerDeploymentRequest request,
        CancellationToken cancellationToken);

    // Validates like StartAsync and creates the deployment's containers, pulling
    // images as needed, without starting them. Repeating it for the same
    // OperationId and Purpose reuses the existing deployment instead of creating
    // a duplicate. Throws ContainerRuntimeException.
    Task<ContainerDeployment> CreateAsync(
        ContainerDeploymentRequest request,
        CancellationToken cancellationToken);

    // Rebinds a deployment previously created from the same request (for example
    // after a process restart) without changing anything in the runtime.
    Task<ContainerDeployment> AttachAsync(
        ContainerDeploymentRequest request,
        CancellationToken cancellationToken);

    // Starts the containers of a created or stopped deployment.
    Task StartExistingAsync(ContainerDeployment deployment, CancellationToken cancellationToken);

    Task<ContainerResourceUsage> GetResourceUsageAsync(
        ContainerDeployment deployment,
        CancellationToken cancellationToken);

    Task<ContainerDeploymentStatus> InspectAsync(
        ContainerDeployment deployment,
        CancellationToken cancellationToken);

    // Returns when the probe succeeds; throws ContainerRuntimeException (NotReady)
    // on timeout or when the service stops.
    Task WaitUntilReadyAsync(
        ContainerDeployment deployment,
        ReadinessProbe probe,
        TimeSpan timeout,
        CancellationToken cancellationToken);

    Task StopAsync(ContainerDeployment deployment, CancellationToken cancellationToken);

    // Stops with an explicit grace period for the processes to save and exit.
    Task StopAsync(ContainerDeployment deployment, TimeSpan gracePeriod, CancellationToken cancellationToken);

    // Kills the containers immediately (no grace period).
    Task KillAsync(ContainerDeployment deployment, CancellationToken cancellationToken);

    // Validates like CreateAsync and recreates the deployment's containers from
    // a changed package without starting them. Named volumes are reattached by
    // name and are never removed, also not when recreation fails.
    Task<ContainerDeployment> RecreateAsync(
        ContainerDeploymentRequest request,
        CancellationToken cancellationToken);

    // Names of the deployment's named volumes (its persistent storage).
    Task<IReadOnlyList<string>> ListVolumesAsync(ContainerDeployment deployment, CancellationToken cancellationToken);

    // Runs a fixed argument list (never a shell string) in the running
    // container of a service. Throws ContainerRuntimeException when the
    // command cannot be run; a non-zero exit code is returned, not thrown.
    Task<ContainerCommandResult> ExecAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken);

    // Runs a fixed argument list as the entrypoint of a temporary container of
    // the service, with the service's volumes; works while the server is stopped.
    // The temporary container is removed also when the call times out or is
    // cancelled.
    Task<ContainerCommandResult> RunUtilityAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken);

    // Copies a file or folder of a workspace into the service's container
    // (running or stopped), including its mounted volumes.
    Task CopyToServiceAsync(
        ContainerDeployment deployment,
        string service,
        IWorkspaceDirectory source,
        string sourcePath,
        string containerPath,
        CancellationToken cancellationToken);

    // The last lines of a service's output (running or stopped). Untrusted.
    Task<string> ReadLogsAsync(
        ContainerDeployment deployment,
        string service,
        int tail,
        TimeSpan timeout,
        CancellationToken cancellationToken);

    // Follows a service's output from its last lines until disposed.
    Task<IInteractiveProcess> FollowLogsAsync(
        ContainerDeployment deployment,
        string service,
        int tail,
        CancellationToken cancellationToken);

    // Starts fixed arguments in the running container of a service, attached
    // to a pseudo-terminal of the given size, as the given user (or the image's
    // user). The process gets TERM=xterm-256color. Disposing the result ends
    // the process and every process started from it inside the container.
    // With maintenance, the process starts in the maintenance container instead.
    Task<ITerminalProcess> StartTerminalAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        TerminalSize size,
        CancellationToken cancellationToken,
        bool maintenance = false);

    // Maintenance mode: a one-off container of the service with the
    // deployment's volumes whose process idles instead of running the image's
    // entrypoint (the game). It publishes no ports. Starting is idempotent.
    Task StartMaintenanceAsync(ContainerDeployment deployment, string service, CancellationToken cancellationToken);

    // Removes the maintenance container; nothing happens when there is none.
    Task StopMaintenanceAsync(ContainerDeployment deployment, CancellationToken cancellationToken);

    Task<bool> IsMaintenanceRunningAsync(ContainerDeployment deployment, CancellationToken cancellationToken);

    // The deployment's named volumes mounted into a service's container (its
    // persistent storage), running or stopped.
    Task<IReadOnlyList<ContainerVolumeMount>> ListVolumeMountsAsync(
        ContainerDeployment deployment,
        string service,
        CancellationToken cancellationToken);

    // Runs a fixed argument list as the given user: in the service's running
    // container, or (running = false) as the entrypoint of a temporary
    // container of the service with its volumes. Input, when given, is copied
    // to the command's standard input. A non-zero exit code is returned.
    Task<ContainerCommandResult> RunAsUserAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        bool running,
        Stream? input,
        TimeSpan timeout,
        CancellationToken cancellationToken);

    // Like RunAsUserAsync, but streams standard output as it is produced (for
    // example a file download) instead of buffering it. Disposing the stream
    // ends the command; reading fails with IOException when it exits unsuccessfully.
    Task<Stream> OpenOutputStreamAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        bool running,
        CancellationToken cancellationToken);

    Task RestartAsync(ContainerDeployment deployment, CancellationToken cancellationToken);

    // Bounded, sanitized output for server-side diagnostics only; never show
    // it to end users.
    Task<string> GetDiagnosticsAsync(
        ContainerDeployment deployment,
        int maxBytes,
        CancellationToken cancellationToken);

    // Stops and removes only this deployment's containers, networks and volumes.
    Task RemoveAsync(ContainerDeployment deployment, CancellationToken cancellationToken);
}

public interface ISmokeTestRunner
{
    // Starts the rendered package, verifies readiness and always removes the
    // deployment again. onStage receives the milestones it passes through.
    // Throws VersionUploadException on failure.
    Task RunAsync(
        Guid operationId,
        IWorkspaceDirectory renderedWorkspace,
        ReadinessProbe probe,
        Func<VersionUploadStage, CancellationToken, Task> onStage,
        CancellationToken cancellationToken);
}
