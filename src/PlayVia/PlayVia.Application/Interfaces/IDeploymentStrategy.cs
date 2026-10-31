using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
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

    // Null when the hosting mode gives PlayVia command and file access to a
    // server's runtime; otherwise a safe explanation.
    string? RuntimeAccessUnavailableReason { get; }

    // Stops gracefully with the given grace period, or kills immediately.
    Task StopAsync(
        ServerRuntimeReference server,
        ShutdownMode mode,
        TimeSpan gracePeriod,
        CancellationToken cancellationToken);

    // Re-renders the pinned package with a new configuration and recreates the
    // runtime without starting it. Persistent storage is reattached, verified
    // to be the same, and never removed.
    Task<ServerDeploymentHandle> ReconfigureAsync(
        ServerDeploymentContext context,
        Func<ServerOperationStage, CancellationToken, Task> onStage,
        CancellationToken cancellationToken);

    // Runs fixed arguments in the running game service (the game console).
    Task<ContainerCommandResult> ExecuteAsync(
        ServerRuntimeReference server,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken);

    // Runs fixed arguments with access to the service's persistent storage,
    // whether or not the server is running (file management).
    Task<ContainerCommandResult> RunUtilityAsync(
        ServerRuntimeReference server,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken);

    // Copies a workspace file or folder ("." for its content) into the service.
    Task CopyToServiceAsync(
        ServerRuntimeReference server,
        string service,
        IWorkspaceDirectory source,
        string sourcePath,
        string containerPath,
        CancellationToken cancellationToken);

    // The last lines of a service's log; untrusted output.
    Task<string> ReadLogsAsync(
        ServerRuntimeReference server,
        string service,
        int tail,
        TimeSpan timeout,
        CancellationToken cancellationToken);

    // Follows a service's log until the returned process is disposed.
    Task<IInteractiveProcess> FollowLogsAsync(
        ServerRuntimeReference server,
        string service,
        int tail,
        CancellationToken cancellationToken);

    // Maintenance mode: the main service's container with the server's
    // storage but without the game (see IContainerRuntime). Starting the game
    // (StartAsync) and deleting the server remove it.
    Task StartMaintenanceAsync(ServerRuntimeReference server, CancellationToken cancellationToken);

    Task StopMaintenanceAsync(ServerRuntimeReference server, CancellationToken cancellationToken);

    // Starts the shell inside the server's main running container (the
    // readiness service, otherwise the first running service), or the
    // maintenance container when nothing else runs, attached to a
    // pseudo-terminal of the given size. The target is resolved from the
    // instance only; clients never choose a container.
    Task<ServerShell> OpenShellAsync(
        ServerRuntimeReference server,
        IReadOnlyList<string> shell,
        string? user,
        TerminalSize size,
        CancellationToken cancellationToken);

    // The server's persistent storage: its main service (the readiness
    // service, otherwise the first service), whether it runs, and the named
    // volumes mounted into it. Resolved from the instance only.
    Task<ServerStorage> GetStorageAsync(ServerRuntimeReference server, CancellationToken cancellationToken);

    // Runs fixed file-management arguments in the service as the given user,
    // whether or not the server is running; input is copied to standard input.
    Task<ContainerCommandResult> RunFileCommandAsync(
        ServerRuntimeReference server,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        Stream? input,
        TimeSpan timeout,
        CancellationToken cancellationToken);

    // Streams the standard output of fixed arguments (a file download).
    Task<Stream> OpenFileStreamAsync(
        ServerRuntimeReference server,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        CancellationToken cancellationToken);
}

public sealed record ServerShell(string Service, ITerminalProcess Process);

public sealed record ServerStorage(string Service, bool Running, IReadOnlyList<ContainerVolumeMount> Volumes);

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
