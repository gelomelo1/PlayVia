using PlayVia.Application.Dtos.Servers;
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

    public Task SendCommandAsync(
        ServerRuntimeReference server,
        string command,
        CancellationToken cancellationToken) =>
        throw Unsupported();

    private DeploymentException Unsupported() =>
        new(DeploymentFailureKind.Unsupported, UnavailableReason);
}
