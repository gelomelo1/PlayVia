using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// Selects the deployment strategy of a server's hosting mode.
public sealed class DeploymentStrategyResolver : IDeploymentStrategyResolver
{
    private readonly Dictionary<HostingMode, IDeploymentStrategy> strategies;

    public DeploymentStrategyResolver(IEnumerable<IDeploymentStrategy> strategies)
    {
        this.strategies = new Dictionary<HostingMode, IDeploymentStrategy>();
        foreach (var strategy in strategies)
        {
            if (!this.strategies.TryAdd(strategy.HostingMode, strategy))
            {
                throw new InvalidOperationException(
                    $"More than one deployment strategy is registered for {strategy.HostingMode}.");
            }
        }
    }

    public IDeploymentStrategy Resolve(HostingMode hostingMode) =>
        strategies.TryGetValue(hostingMode, out var strategy)
            ? strategy
            : throw new DeploymentException(
                DeploymentFailureKind.Unsupported,
                "This hosting mode is not available.");

    public string? GetUnavailableReason(HostingMode hostingMode) =>
        strategies.TryGetValue(hostingMode, out var strategy)
            ? strategy.UnavailableReason
            : "This hosting mode is not available.";
}
