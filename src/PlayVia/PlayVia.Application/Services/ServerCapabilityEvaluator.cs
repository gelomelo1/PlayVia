using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services.Adapters;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// Decides, per server, whether each registered feature can be used now. The
// same evaluation drives the UI and guards every backend endpoint, so a
// hidden or disabled control is never the only protection. Order of checks:
// registry status, version verification, hosting mode, server state.
public sealed class ServerCapabilityEvaluator(IDeploymentStrategyResolver strategies)
{
    private static readonly HashSet<string> RunningFeatures = new(StringComparer.Ordinal)
    {
        FeatureKeys.PlayerCount, FeatureKeys.PlayerList, FeatureKeys.Tps, FeatureKeys.Mspt,
        FeatureKeys.LoadedChunks, FeatureKeys.LoadedEntities, FeatureKeys.GameCommands
    };

    // Features that need no runtime access because they only read PlayVia's records.
    private static readonly HashSet<string> RecordedFeatures = new(StringComparer.Ordinal)
    {
        FeatureKeys.PlayerHistory
    };

    public IReadOnlyList<ServerFeatureDto> Evaluate(ServerManagementContext context)
    {
        var adapter = context.Adapter;
        var registered = adapter?.Features ??
            context.GameAdapters.SelectMany(item => item.Features).DistinctBy(feature => feature.Key).ToArray();
        return registered.Select(feature => Evaluate(context, feature)).ToArray();
    }

    public ServerFeatureDto Evaluate(ServerManagementContext context, string featureKey)
    {
        var feature = (context.Adapter?.Features ?? context.GameAdapters.SelectMany(item => item.Features))
            .FirstOrDefault(item => item.Key == featureKey);
        return feature is null
            ? new ServerFeatureDto(
                featureKey, featureKey, string.Empty, FeatureCategory.Metrics, FeatureAvailability.Unsupported,
                "No adapter for this server registers this feature.", string.Empty,
                RunningFeatures.Contains(featureKey))
            : Evaluate(context, feature);
    }

    // Throws a safe conflict when the feature cannot be used now.
    public ServerFeatureDto Require(ServerManagementContext context, string featureKey)
    {
        var feature = Evaluate(context, featureKey);
        return feature.Availability == FeatureAvailability.Available
            ? feature
            : throw new ServerRequestException(
                ServerRequestFailureKind.Conflict,
                "feature_unavailable",
                $"{feature.Name} is not available for this server: {feature.Reason}");
    }

    public bool IsAvailable(ServerManagementContext context, string featureKey) =>
        Evaluate(context, featureKey).Availability == FeatureAvailability.Available;

    private ServerFeatureDto Evaluate(ServerManagementContext context, RegisteredFeature feature)
    {
        var requiresRunning = RunningFeatures.Contains(feature.Key);
        var (availability, reason) = Decide(context, feature, requiresRunning);
        return new ServerFeatureDto(
            feature.Key,
            feature.Name,
            feature.Description,
            feature.Category,
            availability,
            reason,
            feature.Unit,
            requiresRunning);
    }

    private (FeatureAvailability, string?) Decide(
        ServerManagementContext context,
        RegisteredFeature feature,
        bool requiresRunning)
    {
        switch (feature.Status)
        {
            case RegistryStatus.ComingSoon:
                return (FeatureAvailability.ComingSoon, feature.Requirements);
            case RegistryStatus.Disabled:
                return (FeatureAvailability.Unavailable, "PlayVia has disabled this feature.");
        }

        if (context.Adapter is not { } adapter)
        {
            return (FeatureAvailability.Unknown,
                "This server definition version does not declare an adapter, so PlayVia has not verified this feature.");
        }

        if (adapter.Status != RegistryStatus.Available)
        {
            return (FeatureAvailability.Unavailable, $"The {adapter.Name} adapter is currently not available.");
        }

        var declared = context.VersionFeatures.FirstOrDefault(item => item.Key == feature.Key);
        if (declared is null)
        {
            return (FeatureAvailability.Unsupported,
                $"This server definition version does not declare it. Requirements: {feature.Requirements}");
        }

        if (declared.Verification != FeatureVerification.Verified)
        {
            return (FeatureAvailability.Unsupported, declared.Reason);
        }

        if (RecordedFeatures.Contains(feature.Key))
        {
            return (FeatureAvailability.Available, null);
        }

        var card = context.Card;
        if (strategies.GetUnavailableReason(card.HostingMode) is { } hostingUnavailable)
        {
            return (FeatureAvailability.Unavailable, hostingUnavailable);
        }

        if (strategies.Resolve(card.HostingMode).RuntimeAccessUnavailableReason is { } accessUnavailable)
        {
            return (FeatureAvailability.Unavailable, accessUnavailable);
        }

        if (string.IsNullOrEmpty(card.RuntimeId))
        {
            return (FeatureAvailability.Unavailable, "The server has no runtime resources yet.");
        }

        if (requiresRunning && card.RuntimeState != ServerRuntimeState.Running)
        {
            return (FeatureAvailability.Unavailable, "Start the server to use this feature.");
        }

        return (FeatureAvailability.Available, null);
    }
}
