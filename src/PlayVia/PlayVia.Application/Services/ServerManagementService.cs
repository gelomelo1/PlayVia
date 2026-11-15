using System.Text.Json;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Mappings;
using PlayVia.Application.Services.Adapters;
using PlayVia.Application.Validations;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// Server details page use cases. Every request re-reads the owned server and
// re-evaluates its capabilities, so frontend visibility is never the only
// guard. Metrics are read from the running server or PlayVia's recorded
// observations; nothing is estimated or filled in.
public sealed class ServerManagementService(
    IServerManagementRepository repository,
    IServerLifecycleService lifecycle,
    IServerLifecycleRepository lifecycleRepository,
    IMyServersRepository servers,
    IServerUploadStore uploads,
    ServerCapabilityEvaluator capabilities,
    IDeploymentStrategyResolver strategies,
    IGameAdapterRegistry adapters,
    IGameMonitorRegistry monitorRegistry,
    IServerMonitoringService monitoring,
    GameMetadataLookup metadata,
    ServerConfigurationResolver configurationResolver,
    IServerBackupService backups,
    ServerMetricsCache metricsCache,
    ServerLifecycleOptions options,
    TimeProvider timeProvider,
    ILogger<ServerManagementService> logger) : IServerManagementService
{
    public const int MaxHistoryHours = 168;

    public async Task<ServerDetailsDto?> GetDetailsAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var context = await repository.GetContextAsync(ownerUserId, serverId, cancellationToken);
        if (context is null)
        {
            return null;
        }

        var card = context.Card;
        var games = await metadata.GetAsync([(card.GameExternalProvider, card.GameExternalId)], cancellationToken);
        var snapshot = (await monitoring.GetSnapshotsAsync([MonitorRequest(context)], cancellationToken))[card.Id];
        var now = timeProvider.GetUtcNow();
        var server = MyServersMappings.ToCard(
            card,
            games.GetValueOrDefault((card.GameExternalProvider, card.GameExternalId)),
            snapshot,
            now);

        var features = capabilities.Evaluate(context);
        var graceful = Find(features, FeatureKeys.GracefulShutdown)?.Availability == FeatureAvailability.Available;
        var countdown = graceful &&
            Find(features, FeatureKeys.GameCommands)?.Availability == FeatureAvailability.Available;
        var current = card.LatestOperation;
        var cancellable = current is not null && current.CancellationRequestedAt is null &&
            (current.Status == ServerOperationStatus.Pending ||
             current.Status == ServerOperationStatus.Running && current.Stage == ServerOperationStage.WarningPlayers);
        var runtimeAccess = capabilities.EvaluateRuntime(context, requiresRunning: false).Availability == FeatureAvailability.Available;
        var declaredVersion = context.Adapter is { } registered && context.AdapterConfigurationJson is { } json
            ? adapters.Find(registered.Key)?.GetDeclaredGameVersion(json)
            : null;

        return new ServerDetailsDto(
            server,
            new ServerDefinitionReferenceDto(
                card.ServerDefinitionId,
                card.ServerDefinitionName,
                card.ServerDefinitionVersionId,
                card.Version,
                context.PublisherType,
                context.PublisherType == PublisherType.Platform),
            context.Adapter is { } adapter
                ? new ServerAdapterDto(adapter.Key, adapter.Name, adapter.Status, context.FeaturesVerifiedAt)
                : null,
            new ServerGameVersionDto(
                snapshot.Game.Availability == MonitoringAvailability.Available ? snapshot.Game.Version : null,
                declaredVersion),
            ServerHostingMappings.Connection(card.HostingMode, server.Status, Readiness(context), snapshot.Container),
            ServerHostingMappings.Describe(card.HostingMode, context.HostingProviderName),
            features,
            capabilities.EvaluateRuntime(context, requiresRunning: true, allowMaintenance: true),
            capabilities.EvaluateRuntime(context, requiresRunning: false),
            capabilities.EvaluateRuntime(context, requiresRunning: false),
            new ServerManagementActionsDto(
                server.Actions.CanStart,
                server.Actions.CanStop,
                server.Actions.CanRestart,
                server.Actions.CanDelete,
                graceful,
                countdown,
                cancellable,
                graceful
                    ? null
                    : "PlayVia has not verified that this server saves its data when it is stopped gracefully. " +
                      "A graceful stop still sends a normal stop signal and waits before forcing the container to stop.",
                (int)options.ShutdownWarningDuration.TotalSeconds,
                (int)options.GracefulStopTimeout.TotalSeconds,
                countdown ? ServerRestartValidation.MaxWarningMessageLength : 0,
                // Maintenance needs runtime access (the terminal), not a running game.
                server.Actions.CanStartMaintenance && runtimeAccess,
                server.Actions.CanStopMaintenance),
            context.ConfigurationRevision,
            card.RunningSince,
            now,
            context.Adapter is { } game && context.AdapterConfigurationJson is { } configuration &&
            adapters.Find(game.Key) is IGameAdministrationAdapter administration &&
            administration.GetAdministrationRules(configuration) is var rules
                ? new ServerAdministrationRulesDto(rules.MaxPlayerNameLength, rules.MaxMessageLength, rules.PlayerNameHint)
                : null);
    }

    public async Task<ServerLiveStatisticsDto> GetStatisticsAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        var key = $"{context.Card.RuntimeState}|{context.Card.RuntimeId}|{context.Card.ServerDefinitionVersionId}";
        return await metricsCache.GetOrAddAsync(serverId, key, () => ReadStatisticsAsync(context), cancellationToken);
    }

    // Not bound to one caller's cancellation: the result is shared through the cache.
    private async Task<ServerLiveStatisticsDto> ReadStatisticsAsync(ServerManagementContext context)
    {
        using var timeout = new CancellationTokenSource(options.ConsoleCommandTimeout * 3);
        var cancellationToken = timeout.Token;
        var running = context.Card.RuntimeState == ServerRuntimeState.Running;

        // Every query-type feature the registry knows for this server, in its order.
        var queries = capabilities.Evaluate(context).Where(item => item.Kind == FeatureKind.Query).ToArray();
        var available = queries
            .Where(item => item.Availability == FeatureAvailability.Available)
            .Select(item => item.Key)
            .ToHashSet(StringComparer.Ordinal);

        var readings = new Dictionary<string, ServerStatisticDto>(StringComparer.Ordinal);
        ServerStatisticDto Reading(ServerFeatureDto feature, MetricState state, double? value, string? message,
            DateTimeOffset? observedAt, double? maximum = null, IReadOnlyList<string>? items = null) =>
            new(feature, state, value, maximum, items ?? [], message, observedAt);

        foreach (var feature in queries.Where(item => available.Contains(item.Key)))
        {
            switch (feature.Key)
            {
                case FeatureKeys.PlayerCount:
                    var snapshot = (await monitoring.GetSnapshotsAsync([MonitorRequest(context)], cancellationToken))[context.Card.Id].Game;
                    readings[feature.Key] = snapshot.Availability == MonitoringAvailability.Available &&
                                            snapshot.OnlinePlayers is { } online
                        ? Reading(feature, MetricState.Available, online, null, snapshot.ObservedAt, snapshot.MaxPlayers)
                        : Reading(feature, MetricState.Unavailable, null,
                            snapshot.Message ?? "The player count could not be read.", snapshot.ObservedAt);
                    break;
                case FeatureKeys.PlayerHistory:
                    var latest = await repository.GetLatestMetricSampleAsync(
                        context.Card.Id, ServerMetrics.PlayerCount, cancellationToken);
                    var interval = $"PlayVia records the player count about every {(int)options.MetricSampleInterval.TotalMinutes} minutes while the server runs; the chart is on the Performance tab.";
                    readings[feature.Key] = latest is null
                        ? Reading(feature, MetricState.Unavailable, null, "Nothing recorded yet. " + interval, null)
                        : Reading(feature, MetricState.Available, latest.Value, "Latest recorded value. " + interval, latest.ObservedAt);
                    break;
            }
        }

        var console = Console(context);
        var runtimeAdapter = RuntimeAdapter(context);
        if (console is not null && runtimeAdapter is not null)
        {
            var consoleMetrics = available.Where(key => !readings.ContainsKey(key) && key != FeatureKeys.PlayerList)
                .ToHashSet(StringComparer.Ordinal);
            if (consoleMetrics.Count > 0)
            {
                foreach (var reading in await runtimeAdapter.ReadMetricsAsync(
                             context.AdapterConfigurationJson!, consoleMetrics, console, cancellationToken))
                {
                    if (consoleMetrics.Contains(reading.Key))
                    {
                        readings[reading.Key] = Reading(
                            queries.Single(item => item.Key == reading.Key),
                            reading.State, reading.Value, reading.Message, reading.ObservedAt);
                    }
                }
            }

            if (available.Contains(FeatureKeys.PlayerList))
            {
                var players = await runtimeAdapter.ReadPlayersAsync(context.AdapterConfigurationJson!, console, cancellationToken);
                readings[FeatureKeys.PlayerList] = Reading(
                    queries.Single(item => item.Key == FeatureKeys.PlayerList),
                    players.State,
                    players.State == MetricState.Available ? players.Names.Count : null,
                    players.State == MetricState.Available && players.Names.Count == 0 ? "Nobody is online." : players.Message,
                    timeProvider.GetUtcNow(),
                    players.MaxPlayers,
                    players.Names);
            }
        }

        var statistics = queries
            .Select(feature => readings.GetValueOrDefault(feature.Key) ?? feature.Availability switch
            {
                FeatureAvailability.Available => Reading(feature, MetricState.Unavailable, null, "The value could not be read.", null),
                FeatureAvailability.Unavailable when !running =>
                    Reading(feature, MetricState.NotRunning, null, "The server is not running.", null),
                FeatureAvailability.Unavailable => Reading(feature, MetricState.Unavailable, null, feature.Reason, null),
                _ => Reading(feature, MetricState.Unsupported, null, feature.Reason, null)
            })
            .ToArray();

        return new ServerLiveStatisticsDto(statistics, timeProvider.GetUtcNow());
    }

    public async Task<ServerResourceUsageDto> GetResourceUsageAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        var capability = capabilities.EvaluateRuntime(context, requiresRunning: true);
        if (capability.Availability != FeatureAvailability.Available)
        {
            var state = context.Card.RuntimeState == ServerRuntimeState.Running ? MetricState.Unsupported : MetricState.NotRunning;
            return new ServerResourceUsageDto(capability, state, null, null, null, null,
                state == MetricState.NotRunning ? "The server is not running, so its containers use no resources." : capability.Reason,
                null);
        }

        var container = (await monitoring.GetSnapshotsAsync([MonitorRequest(context)], cancellationToken))[context.Card.Id].Container;
        var usage = container.Observation?.Usage;
        if (container.Availability != MonitoringAvailability.Available || usage is null ||
            usage.CpuPercent is null && usage.MemoryUsageBytes is null)
        {
            return new ServerResourceUsageDto(capability, MetricState.Unavailable, null, null, null, null,
                container.Message ?? "The runtime did not report resource usage.", container.ObservedAt);
        }

        return new ServerResourceUsageDto(
            capability,
            MetricState.Available,
            usage.CpuPercent,
            usage.MemoryUsageBytes,
            usage.MemoryLimitBytes,
            usage.MemoryUsageBytes is { } used && usage.MemoryLimitBytes is > 0 and var limit
                ? Math.Round(100.0 * used / limit, 2)
                : null,
            null,
            container.ObservedAt);
    }

    public async Task<ServerMetricHistoryDto> GetHistoryAsync(
        Guid ownerUserId,
        Guid serverId,
        string metric,
        int hours,
        CancellationToken cancellationToken)
    {
        if (metric is null || !ServerMetrics.All.TryGetValue(metric, out var descriptor))
        {
            throw Invalid("metric_not_supported",
                $"Recorded metrics are: {string.Join(", ", ServerMetrics.All.Keys)}.", "metric");
        }

        if (hours is < 1 or > MaxHistoryHours)
        {
            throw Invalid("range_invalid", $"The range must be between 1 and {MaxHistoryHours} hours.", "hours");
        }

        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        // The player count is an adapter feature; CPU and memory come from the runtime.
        FeatureAvailability availability;
        string? reason;
        if (metric == ServerMetrics.PlayerCount)
        {
            var feature = capabilities.Evaluate(context, FeatureKeys.PlayerHistory);
            (availability, reason) = (feature.Availability, feature.Reason);
        }
        else
        {
            var runtime = capabilities.EvaluateRuntime(context, requiresRunning: false);
            (availability, reason) = (runtime.Availability, runtime.Reason);
        }

        var to = timeProvider.GetUtcNow();
        var from = to.AddHours(-hours);
        // Recorded samples stay visible while the feature is only temporarily unusable.
        var points = availability is FeatureAvailability.Available or FeatureAvailability.Unavailable
            ? await repository.GetMetricSamplesAsync(serverId, metric, from, to, cancellationToken)
            : [];

        return new ServerMetricHistoryDto(
            metric,
            descriptor.Label,
            descriptor.Unit,
            from,
            to,
            (int)options.MetricSampleInterval.TotalSeconds,
            availability,
            availability == FeatureAvailability.Available
                ? points.Count == 0 ? "No observations were recorded in this range yet. Samples are recorded while the server runs." : null
                : reason,
            points);
    }

    public async Task<ConsoleCommandResultDto> ExecuteCommandAsync(
        Guid ownerUserId,
        Guid serverId,
        ConsoleCommandRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        capabilities.Require(context, FeatureKeys.GameCommands);

        var adapter = RuntimeAdapter(context) ?? throw Unavailable("The game console is not available for this server.");
        var plan = adapter.PlanCommand(context.AdapterConfigurationJson!, request.Command ?? string.Empty);
        if (!plan.IsAllowed)
        {
            throw Invalid(plan.RejectionCode!, plan.RejectionMessage!, "command");
        }

        var console = Console(context) ?? throw Unavailable("The game console is not available for this server.");
        var commandName = GameCommandPolicy.Validate(request.Command).Command!.Split(' ', 2)[0];
        logger.LogInformation(
            "User {UserId} ran the game command '{Command}' on server {ServerId}.",
            ownerUserId,
            commandName,
            serverId);

        string output;
        try
        {
            output = await console.ExecuteAsync(plan.Arguments!, cancellationToken);
        }
        catch (GameConsoleException exception)
        {
            throw new ServerRequestException(ServerRequestFailureKind.Unavailable, "console_unavailable", exception.Message);
        }

        var clean = ConsoleOutputSanitizer.Sanitize(output, options.MaxConsoleOutputCharacters, RuntimeAdapter(context));
        var truncated = clean.Length >= options.MaxConsoleOutputCharacters;
        return new ConsoleCommandResultDto(
            plan.Arguments![^1],
            clean,
            truncated,
            timeProvider.GetUtcNow());
    }

    public async Task<ServerConfigurationDto> GetConfigurationAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        var feature = capabilities.Evaluate(context, FeatureKeys.ManagedConfiguration);
        var (fields, warning) = CreateServerWizardMappings.ParseManifest(context.UserManifestJson);
        var current = ServerRequestValidator.DeserializeConfiguration(context.ConfigurationJson);
        return new ServerConfigurationDto(
            context.ConfigurationRevision,
            fields.Select(field => current.TryGetValue(field.Id, out var value) ? field with { Value = value } : field).ToArray(),
            warning,
            feature,
            "Saving stops the server if it is running, renders the version's package with the new values, recreates " +
            "the container with the same persistent volumes and starts it again if it was running.",
            [
                "Changed values reach the container as part of its package (for example environment variables). " +
                "Files already stored in the server's volume are not rewritten by PlayVia.",
                // How the image applies the settings, as the game's adapter verified it.
                feature.Availability == FeatureAvailability.Available && !string.IsNullOrWhiteSpace(feature.Reason)
                    ? feature.Reason
                    : "PlayVia cannot verify how this server's image applies changed settings to files in its storage.",
                "Persistent volumes are never deleted or reset to apply a configuration change."
            ]);
    }

    public async Task<ServerOperationAcceptedDto> UpdateConfigurationAsync(
        Guid ownerUserId,
        Guid serverId,
        UpdateServerConfigurationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        RequireBackupDecision(request.Backup);
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        capabilities.Require(context, FeatureKeys.ManagedConfiguration);

        var configuration = request.Configuration ?? new Dictionary<string, JsonElement>();
        var shape = ServerRequestValidator.ValidateCreate(new CreateServerRequest(
            context.Card.ServerDefinitionVersionId, context.Card.Name, configuration, context.Card.HostingMode));
        var resolution = configurationResolver.Resolve(context.UserManifestJson, configuration);
        var issues = shape.Concat(resolution.Issues).ToArray();
        if (issues.Length > 0)
        {
            throw new ServerRequestException(
                ServerRequestFailureKind.Validation,
                "configuration_invalid",
                issues.Length == 1 ? issues[0].Message : $"The configuration is invalid. {issues.Length} problems were found.",
                issues);
        }

        var restart = request.Restart ?? new ServerRestartOptions();
        ServerRestartValidation.Require(context, restart, capabilities, adapters);
        var serialized = ServerRequestValidator.SerializeConfiguration(configuration);
        return await lifecycle.AcceptAsync(
            new ServerOperationCommand(
                ownerUserId,
                serverId,
                ServerOperationType.UpdateConfiguration,
                request.IdempotencyKey,
                new ServerOperationPayload
                {
                    Backup = request.Backup.BackupRequested,
                    Configuration = JsonDocument.Parse(serialized).RootElement.Clone(),
                    Mode = restart.Mode,
                    WarnPlayers = restart.WarnPlayers,
                    WarningMessage = restart.WarningMessage?.Trim() is { Length: > 0 } message ? message : null
                }.Serialize(),
                new ConfigurationChange(serialized, request.ExpectedRevision)),
            cancellationToken);
    }

    public async Task<ServerOperationAcceptedDto> RequestShutdownAsync(
        Guid ownerUserId,
        Guid serverId,
        ServerOperationType type,
        ServerShutdownRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (type is not (ServerOperationType.Stop or ServerOperationType.Restart))
        {
            throw Invalid("operation_not_supported", "Only stop and restart take shutdown options.", "type");
        }

        if (!Enum.IsDefined(request.Mode))
        {
            throw Invalid("mode_invalid", "The shutdown mode is invalid.", "mode");
        }

        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        ServerRestartValidation.Require(context, request.Options, capabilities, adapters);

        return await lifecycle.AcceptAsync(
            new ServerOperationCommand(
                ownerUserId,
                serverId,
                type,
                request.IdempotencyKey,
                new ServerOperationPayload
                {
                    Mode = request.Mode,
                    WarnPlayers = request.WarnPlayers,
                    WarningMessage = request.WarningMessage?.Trim() is { Length: > 0 } message ? message : null
                }.Serialize()),
            cancellationToken);
    }

    public async Task CancelOperationAsync(
        Guid ownerUserId,
        Guid serverId,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        await lifecycleRepository.RequestCancellationAsync(ownerUserId, serverId, operationId, cancellationToken);

        // A cancelled pending operation never runs, so the validated upload it
        // would have staged is removed now instead of being left behind.
        if (await servers.GetOperationAsync(ownerUserId, serverId, operationId, cancellationToken) is
                { Status: ServerOperationStatus.Cancelled } operation &&
            ServerOperationPayload.Parse(operation.PayloadJson).UploadId is { } uploadId)
        {
            await uploads.DeleteAsync(uploadId, CancellationToken.None);
        }
    }

    public async Task<ServerOperationAcceptedDto> RequestMaintenanceAsync(
        Guid ownerUserId,
        Guid serverId,
        ServerOperationType type,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (type is not (ServerOperationType.StartMaintenance or ServerOperationType.StopMaintenance))
        {
            throw new ArgumentOutOfRangeException(nameof(type));
        }

        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        capabilities.RequireRuntime(context, requiresRunning: false, "Maintenance mode");
        logger.LogInformation("User {UserId} requested {Operation} for server {ServerId}.", ownerUserId, type, serverId);
        return await lifecycle.AcceptAsync(
            new ServerOperationCommand(ownerUserId, serverId, type, idempotencyKey), cancellationToken);
    }

    public async Task<ServerBackupsDto> GetBackupsAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        return new ServerBackupsDto(
            backups.IsMock,
            backups.IsMock
                ? "Backups are not implemented yet. These records only show that a backup was requested before a change: " +
                  "no data was copied and nothing can be restored."
                : "Backups of this server.",
            await backups.ListAsync(serverId, cancellationToken));
    }

    internal static void RequireBackupDecision(BackupDecision? decision)
    {
        if (decision is null || !decision.BackupRequested && !decision.ProceedWithoutBackup)
        {
            throw Invalid(
                "backup_decision_required",
                "Choose whether to request a backup, or confirm that you want to continue without one.",
                "backup");
        }
    }

    private async Task<ServerManagementContext> RequireContextAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken) =>
        await repository.GetContextAsync(ownerUserId, serverId, cancellationToken)
        ?? throw ServerRequestException.NotFound("Server");

    private ServerReadiness Readiness(ServerManagementContext context) =>
        ServerReadiness.From(monitorRegistry.Parse(context.Card.MonitoringConfigurationJson).Configuration);

    private ServerMonitorRequest MonitorRequest(ServerManagementContext context) =>
        new(
            context.Card.Id,
            context.Card.HostingMode,
            context.Card.RuntimeId,
            MyServersMappings.Status(context.Card) == ServerLifecycleStatus.Running,
            monitorRegistry.Parse(context.Card.MonitoringConfigurationJson).Configuration);

    private IGameRuntimeAdapter? RuntimeAdapter(ServerManagementContext context) =>
        context.Adapter is { } adapter && context.AdapterConfigurationJson is not null
            ? adapters.Find(adapter.Key) as IGameRuntimeAdapter
            : null;

    private IGameConsole? Console(ServerManagementContext context)
    {
        var adapter = RuntimeAdapter(context);
        var service = adapter?.GetService(context.AdapterConfigurationJson!);
        if (adapter is null || service is null || context.Card.RuntimeState != ServerRuntimeState.Running)
        {
            return null;
        }

        var card = context.Card;
        return new ServerGameConsole(
            strategies.Resolve(card.HostingMode),
            new ServerRuntimeReference(card.Id, card.HostingMode, card.RuntimeId, Readiness(context)),
            service,
            options,
            logger,
            adapter);
    }

    private static ServerFeatureDto? Find(IReadOnlyList<ServerFeatureDto> features, string key) =>
        features.FirstOrDefault(item => item.Key == key);

    private static ServerRequestException Invalid(string code, string message, string property) =>
        new(ServerRequestFailureKind.Validation, code, message, [new ServerIssue(code, message, property)]);

    private static ServerRequestException Unavailable(string message) =>
        new(ServerRequestFailureKind.Conflict, "feature_unavailable", message);
}
