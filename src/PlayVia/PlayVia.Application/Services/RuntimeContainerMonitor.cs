using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// Container-level monitoring through the hosting mode's deployment strategy.
// It only reads; it never changes lifecycle state.
public sealed class RuntimeContainerMonitor(
    IDeploymentStrategyResolver strategies,
    TimeProvider timeProvider,
    ILogger<RuntimeContainerMonitor> logger) : IContainerMonitor
{
    public bool Supports(HostingMode hostingMode) => true;

    public async Task<ContainerMonitorSnapshot> GetSnapshotAsync(
        ServerMonitorRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var strategy = strategies.Resolve(request.HostingMode);
            var observation = await strategy.InspectAsync(
                new ServerRuntimeReference(
                    request.ServerInstanceId,
                    request.HostingMode,
                    request.RuntimeId,
                    ServerReadiness.From(request.Configuration)),
                includeResourceUsage: true,
                cancellationToken);
            return observation.Exists
                ? new ContainerMonitorSnapshot(MonitoringAvailability.Available, null, observation, observation.ObservedAt)
                : new ContainerMonitorSnapshot(
                    MonitoringAvailability.Unavailable,
                    "The server's container was not found.",
                    observation,
                    observation.ObservedAt);
        }
        catch (DeploymentException exception) when (exception.Kind == DeploymentFailureKind.Unsupported)
        {
            return new ContainerMonitorSnapshot(
                MonitoringAvailability.NotSupported,
                "Container monitoring is not available for this hosting mode.",
                null,
                null);
        }
        catch (DeploymentException exception)
        {
            logger.LogDebug(exception, "Container monitoring of server {ServerId} failed.", request.ServerInstanceId);
            return new ContainerMonitorSnapshot(
                MonitoringAvailability.Unavailable,
                "Container information is temporarily unavailable.",
                null,
                timeProvider.GetUtcNow());
        }
    }
}
