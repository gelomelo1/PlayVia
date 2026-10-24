using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Interfaces;

// Runtime-neutral container lifecycle. The first implementation uses local
// Docker Compose; it serves both temporary validation deployments and future
// server-instance operations.
public interface IContainerRuntime
{
    // Validates the package's Compose configuration against the security policy
    // and starts it as an isolated deployment. Throws ContainerRuntimeException.
    Task<ContainerDeployment> StartAsync(
        ContainerDeploymentRequest request,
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
