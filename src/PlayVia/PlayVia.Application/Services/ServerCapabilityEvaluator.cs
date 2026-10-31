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
// registry status, adapter implementation, version verification, hosting
// mode, server state.
//
// Runtime capabilities (container command line, container metrics) belong to
// the hosting runtime, not to a game adapter, and are evaluated separately.
public sealed class ServerCapabilityEvaluator(
    IDeploymentStrategyResolver strategies,
    IGameAdapterRegistry adapters)
{
    // Features that read from or send commands to the running game process.
    private static readonly HashSet<string> RunningFeatures = new(StringComparer.Ordinal)
    {
        FeatureKeys.PlayerCount, FeatureKeys.PlayerList, FeatureKeys.Tps, FeatureKeys.Mspt,
        FeatureKeys.LoadedChunks, FeatureKeys.LoadedEntities, FeatureKeys.GameCommands,
        FeatureKeys.PlayerKick, FeatureKeys.Whitelist, FeatureKeys.PlayerMessages, FeatureKeys.Operators
    };

    // Features that need no runtime access because they only read PlayVia's records.
    private static readonly HashSet<string> RecordedFeatures = new(StringComparer.Ordinal)
    {
        FeatureKeys.PlayerHistory
    };

    // Every feature registered for the server's adapter (or, without one, for
    // its game's adapters), in the registry's stable display order.
    public IReadOnlyList<ServerFeatureDto> Evaluate(ServerManagementContext context) =>
        Registered(context)
            .Select(item => Evaluate(context, item.AdapterKey, item.Feature))
            .OrderBy(item => item.DisplayOrder)
            .ThenBy(item => item.Key, StringComparer.Ordinal)
            .ToArray();

    public ServerFeatureDto Evaluate(ServerManagementContext context, string featureKey)
    {
        var match = Registered(context).FirstOrDefault(item => item.Feature.Key == featureKey);
        return match.Feature is null
            ? new ServerFeatureDto(
                featureKey, featureKey, string.Empty, FeatureCategory.Metrics, FeatureKind.Query, int.MaxValue, false,
                FeatureVersionSupport.NotDeclared, FeatureAvailability.Unsupported,
                "No adapter for this server registers this feature.", string.Empty,
                RunningFeatures.Contains(featureKey))
            : Evaluate(context, match.AdapterKey, match.Feature);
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

    // A capability of the hosting runtime itself, independent of the game:
    // available when the hosting mode gives PlayVia runtime access and the
    // server has runtime resources (and runs, when that is required).
    // With allowMaintenance, a server in maintenance mode counts as running
    // (its container runs, without the game).
    public RuntimeCapabilityDto EvaluateRuntime(
        ServerManagementContext context, bool requiresRunning, bool allowMaintenance = false) =>
        RuntimeProblem(
                context,
                requiresRunning && !(allowMaintenance && context.Card.MaintenanceSince is not null),
                allowMaintenance ? "Start the server, or maintenance mode, to use this." : "Start the server to use this.") is
            { } problem
            ? new RuntimeCapabilityDto(FeatureAvailability.Unavailable, problem)
            : new RuntimeCapabilityDto(FeatureAvailability.Available, null);

    public void RequireRuntime(ServerManagementContext context, bool requiresRunning, string what, bool allowMaintenance = false)
    {
        var capability = EvaluateRuntime(context, requiresRunning, allowMaintenance);
        if (capability.Availability != FeatureAvailability.Available)
        {
            throw new ServerRequestException(
                ServerRequestFailureKind.Conflict,
                "runtime_unavailable",
                $"{what} is not available for this server: {capability.Reason}");
        }
    }

    private static IEnumerable<(string AdapterKey, RegisteredFeature Feature)> Registered(ServerManagementContext context) =>
        context.Adapter is { } adapter
            ? adapter.Features.Select(feature => (adapter.Key, feature))
            : context.GameAdapters
                .SelectMany(item => item.Features.Select(feature => (item.Key, feature)))
                .DistinctBy(item => item.feature.Key);

    private ServerFeatureDto Evaluate(ServerManagementContext context, string adapterKey, RegisteredFeature feature)
    {
        var requiresRunning = RunningFeatures.Contains(feature.Key);
        var implemented = adapters.Find(adapterKey)?.ImplementedFeatures.Contains(feature.Key) == true;
        var declared = context.Adapter is null
            ? null
            : context.VersionFeatures.FirstOrDefault(item => item.Key == feature.Key);
        var versionSupport = context.Adapter is null ? FeatureVersionSupport.NotVerified
            : declared is null ? FeatureVersionSupport.NotDeclared
            : declared.Verification == FeatureVerification.Verified ? FeatureVersionSupport.Verified
            : FeatureVersionSupport.Unsupported;
        var (availability, reason) = Decide(context, feature, implemented, declared, requiresRunning);
        return new ServerFeatureDto(
            feature.Key,
            feature.Name,
            feature.Description,
            feature.Category,
            feature.Kind,
            feature.DisplayOrder,
            implemented,
            versionSupport,
            availability,
            reason,
            feature.Unit,
            requiresRunning,
            feature.Requirements);
    }

    private (FeatureAvailability, string?) Decide(
        ServerManagementContext context,
        RegisteredFeature feature,
        bool implemented,
        VersionFeatureEntry? declared,
        bool requiresRunning)
    {
        switch (feature.Status)
        {
            case RegistryStatus.ComingSoon:
                return (FeatureAvailability.ComingSoon, feature.Requirements);
            case RegistryStatus.Disabled:
                return (FeatureAvailability.Unavailable, "PlayVia has disabled this feature.");
        }

        // A registered feature without code is never offered, whatever a version claims.
        if (!implemented)
        {
            return (FeatureAvailability.Unsupported, $"Not implemented by the adapter. {feature.Requirements}");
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

        return RuntimeProblem(context, requiresRunning, "Start the server to use this feature.") is { } problem
            ? (FeatureAvailability.Unavailable, problem)
            : (FeatureAvailability.Available, null);
    }

    private string? RuntimeProblem(ServerManagementContext context, bool requiresRunning, string notRunning)
    {
        var card = context.Card;
        if (strategies.GetUnavailableReason(card.HostingMode) is { } hostingUnavailable)
        {
            return hostingUnavailable;
        }

        if (strategies.Resolve(card.HostingMode).RuntimeAccessUnavailableReason is { } accessUnavailable)
        {
            return accessUnavailable;
        }

        if (string.IsNullOrEmpty(card.RuntimeId))
        {
            return "The server has no runtime resources yet.";
        }

        return requiresRunning && card.RuntimeState != ServerRuntimeState.Running ? notRunning : null;
    }
}
