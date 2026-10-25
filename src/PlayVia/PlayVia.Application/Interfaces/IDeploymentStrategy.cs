using PlayVia.Application.Dtos.Servers;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Interfaces;

// Lifecycle operations for one hosting mode. Implementations throw
// DeploymentException with a classified, safe message; they never return raw
// runtime output. Every operation must be safe to repeat for the same instance.
public interface IDeploymentStrategy
{
    HostingMode HostingMode { get; }

    // Null when new servers may be created with this strategy; otherwise a
    // safe explanation of why the hosting mode is unavailable.
    string? UnavailableReason { get; }

    // Materializes the pinned package with the instance's configuration and
    // creates, but does not start, its runtime. Reports the stages it passes.
    Task<ServerDeploymentHandle> CreateAsync(
        ServerDeploymentContext context,
        Func<ServerOperationStage, CancellationToken, Task> onStage,
        CancellationToken cancellationToken);

    Task StartAsync(ServerRuntimeReference server, CancellationToken cancellationToken);

    // Returns once server.Readiness is satisfied; throws NotReady on timeout.
    Task WaitUntilReadyAsync(
        ServerRuntimeReference server,
        TimeSpan timeout,
        CancellationToken cancellationToken);

    Task StopAsync(ServerRuntimeReference server, CancellationToken cancellationToken);

    Task<ServerRuntimeObservation> InspectAsync(
        ServerRuntimeReference server,
        bool includeResourceUsage,
        CancellationToken cancellationToken);

    // Removes every runtime resource of the instance, including retained game
    // data; succeeds when nothing was left to remove.
    Task DeleteAsync(ServerRuntimeReference server, CancellationToken cancellationToken);

    Task SendCommandAsync(
        ServerRuntimeReference server,
        string command,
        CancellationToken cancellationToken);
}

public interface IDeploymentStrategyResolver
{
    // Throws DeploymentException (Unsupported) when the mode cannot deploy.
    IDeploymentStrategy Resolve(HostingMode hostingMode);

    // Null when new servers may use the mode; otherwise a safe explanation.
    string? GetUnavailableReason(HostingMode hostingMode);
}

// Extension point for provider-specific integrations (Hetzner, AWS, Azure...).
// Key matches HostingProvider.Key. No provider integration exists yet.
public interface IHostingProvider
{
    string Key { get; }

    IReadOnlyCollection<HostingMode> SupportedHostingModes { get; }

    IInfrastructureProvisioner Provisioner { get; }
}

// Extension point for creating and releasing the infrastructure (machines,
// networks) a BYOC or PlayVia-hosted deployment needs before its containers can
// run. Database transactions cannot roll this work back; callers must release
// explicitly. No implementation exists yet.
public interface IInfrastructureProvisioner
{
    // Returns an opaque infrastructure identifier; must be idempotent per instance.
    Task<string> ProvisionAsync(Guid serverInstanceId, CancellationToken cancellationToken);

    Task ReleaseAsync(string infrastructureId, CancellationToken cancellationToken);
}
