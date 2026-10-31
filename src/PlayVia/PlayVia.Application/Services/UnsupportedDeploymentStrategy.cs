using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// Shared behavior of hosting modes whose deployment is not implemented yet:
// every operation fails clearly instead of pretending to work.
public abstract class UnsupportedDeploymentStrategy : IDeploymentStrategy
{
    public abstract HostingMode HostingMode { get; }

    public abstract string UnavailableReason { get; }

    string? IDeploymentStrategy.UnavailableReason => UnavailableReason;

    public Task<ServerDeploymentHandle> CreateAsync(
        ServerDeploymentContext context,
        Func<ServerOperationStage, CancellationToken, Task> onStage,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task StartAsync(ServerRuntimeReference server, CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task WaitUntilReadyAsync(
        ServerRuntimeReference server,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task StopAsync(ServerRuntimeReference server, CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task<ServerRuntimeObservation> InspectAsync(
        ServerRuntimeReference server,
        bool includeResourceUsage,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task DeleteAsync(ServerRuntimeReference server, CancellationToken cancellationToken) =>
        throw Unsupported();

    public string RuntimeAccessUnavailableReason => UnavailableReason;

    string? IDeploymentStrategy.RuntimeAccessUnavailableReason => RuntimeAccessUnavailableReason;

    public Task StopAsync(
        ServerRuntimeReference server,
        ShutdownMode mode,
        TimeSpan gracePeriod,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task<ServerDeploymentHandle> ReconfigureAsync(
        ServerDeploymentContext context,
        Func<ServerOperationStage, CancellationToken, Task> onStage,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task<ContainerCommandResult> ExecuteAsync(
        ServerRuntimeReference server,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task<ContainerCommandResult> RunUtilityAsync(
        ServerRuntimeReference server,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task CopyToServiceAsync(
        ServerRuntimeReference server,
        string service,
        IWorkspaceDirectory source,
        string sourcePath,
        string containerPath,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task<string> ReadLogsAsync(
        ServerRuntimeReference server,
        string service,
        int tail,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task<IInteractiveProcess> FollowLogsAsync(
        ServerRuntimeReference server,
        string service,
        int tail,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task StartMaintenanceAsync(ServerRuntimeReference server, CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task StopMaintenanceAsync(ServerRuntimeReference server, CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task<ServerShell> OpenShellAsync(
        ServerRuntimeReference server,
        IReadOnlyList<string> shell,
        string? user,
        TerminalSize size,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task<ServerStorage> GetStorageAsync(ServerRuntimeReference server, CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task<ContainerCommandResult> RunFileCommandAsync(
        ServerRuntimeReference server,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        Stream? input,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    public Task<Stream> OpenFileStreamAsync(
        ServerRuntimeReference server,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    private DeploymentException Unsupported() =>
        new(DeploymentFailureKind.Unsupported, UnavailableReason);
}
