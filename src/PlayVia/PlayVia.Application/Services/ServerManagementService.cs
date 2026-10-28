using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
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
public sealed partial class ServerManagementService(
    IServerManagementRepository repository,
    IServerLifecycleService lifecycle,
    IServerLifecycleRepository lifecycleRepository,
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
    public const string PlayerCountMetric = "player-count";
    public const int MaxHistoryHours = 168;

    [GeneratedRegex("§.", RegexOptions.CultureInvariant)]
    private static partial Regex FormattingCodePattern();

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
        var snapshots = await monitoring.GetSnapshotsAsync([MonitorRequest(context)], cancellationToken);
        var now = timeProvider.GetUtcNow();
        var server = MyServersMappings.ToCard(
            card,
            games.GetValueOrDefault((card.GameExternalProvider, card.GameExternalId)),
            snapshots[card.Id],
            now);

        var features = capabilities.Evaluate(context);
        var graceful = Find(features, FeatureKeys.GracefulShutdown)?.Availability == FeatureAvailability.Available;
        var countdown = graceful &&
            Find(features, FeatureKeys.GameCommands)?.Availability == FeatureAvailability.Available;
        var current = card.LatestOperation;
        var cancellable = current is not null && current.CancellationRequestedAt is null &&
            (current.Status == ServerOperationStatus.Pending ||
             current.Status == ServerOperationStatus.Running && current.Stage == ServerOperationStage.WarningPlayers);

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
            features,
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
                      "A graceful stop still sends a normal stop signal and waits before forcing the container to stop."),
            context.ConfigurationRevision,
            card.RunningSince,
            now);
    }

    public async Task<ServerMetricsDto> GetMetricsAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        var key = $"{context.Card.RuntimeState}|{context.Card.RuntimeId}|{context.Card.ServerDefinitionVersionId}";
        return await metricsCache.GetOrAddAsync(serverId, key, () => ReadMetricsAsync(context));
    }

    // Not bound to one caller's cancellation: the result is shared through the cache.
    private async Task<ServerMetricsDto> ReadMetricsAsync(ServerManagementContext context)
    {
        using var timeout = new CancellationTokenSource(options.ConsoleCommandTimeout * 3);
        var cancellationToken = timeout.Token;
        var running = context.Card.RuntimeState == ServerRuntimeState.Running;
        var registered = context.Adapter?.Features ??
            context.GameAdapters.SelectMany(item => item.Features).DistinctBy(item => item.Key).ToArray();
        var metricFeatures = registered
            .Where(item => item.Category == FeatureCategory.Metrics && item.Key != FeatureKeys.PlayerHistory)
            .ToArray();

        var evaluations = metricFeatures.ToDictionary(item => item.Key, item => capabilities.Evaluate(context, item.Key));
        var available = evaluations.Values
            .Where(item => item.Availability == FeatureAvailability.Available)
            .Select(item => item.Key)
            .ToHashSet(StringComparer.Ordinal);

        var readings = new Dictionary<string, MetricReading>(StringComparer.Ordinal);
        if (available.Contains(FeatureKeys.PlayerCount))
        {
            var snapshot = (await monitoring.GetSnapshotsAsync([MonitorRequest(context)], cancellationToken))[context.Card.Id].Game;
            readings[FeatureKeys.PlayerCount] = snapshot.Availability == MonitoringAvailability.Available &&
                                                snapshot.OnlinePlayers is { } online
                ? new MetricReading(FeatureKeys.PlayerCount, MetricState.Available, online,
                    snapshot.MaxPlayers is { } max ? $"of {max} slots" : null, snapshot.ObservedAt)
                : new MetricReading(FeatureKeys.PlayerCount, MetricState.Unavailable, null,
                    snapshot.Message ?? "The player count could not be read.", snapshot.ObservedAt);
        }

        var console = Console(context);
        var runtimeAdapter = RuntimeAdapter(context);
        PlayerListReading? players = null;
        if (console is not null && runtimeAdapter is not null)
        {
            var consoleMetrics = available.Where(key => key != FeatureKeys.PlayerCount).ToHashSet(StringComparer.Ordinal);
            if (consoleMetrics.Count > 0)
            {
                foreach (var reading in await runtimeAdapter.ReadMetricsAsync(
                             context.AdapterConfigurationJson!, consoleMetrics, console, cancellationToken))
                {
                    if (consoleMetrics.Contains(reading.Key))
                    {
                        readings[reading.Key] = reading;
                    }
                }
            }

            if (capabilities.IsAvailable(context, FeatureKeys.PlayerList))
            {
                players = await runtimeAdapter.ReadPlayersAsync(context.AdapterConfigurationJson!, console, cancellationToken);
            }
        }

        var metrics = metricFeatures
            .Select(feature =>
            {
                var evaluation = evaluations[feature.Key];
                var reading = readings.GetValueOrDefault(feature.Key) ?? (evaluation.Availability switch
                {
                    FeatureAvailability.Available => new MetricReading(feature.Key, MetricState.Unavailable, null,
                        "The value could not be read.", null),
                    FeatureAvailability.Unavailable when !running =>
                        new MetricReading(feature.Key, MetricState.NotRunning, null, "The server is not running.", null),
                    FeatureAvailability.Unavailable =>
                        new MetricReading(feature.Key, MetricState.Unavailable, null, evaluation.Reason, null),
                    _ => new MetricReading(feature.Key, MetricState.Unsupported, null, evaluation.Reason, null)
                });
                return new ServerMetricDto(
                    feature.Key, feature.Name, feature.Unit, reading.State, reading.Value, reading.Message, reading.ObservedAt);
            })
            .ToArray();

        var count = readings.GetValueOrDefault(FeatureKeys.PlayerCount);
        var playerList = capabilities.Evaluate(context, FeatureKeys.PlayerList);
        var playersDto = players is not null
            ? new ServerPlayersDto(players.State, players.OnlinePlayers ?? (int?)count?.Value,
                players.MaxPlayers, players.Names, true, players.Message)
            : new ServerPlayersDto(
                count?.State ?? (running ? MetricState.Unsupported : MetricState.NotRunning),
                count?.Value is { } value ? (int)value : null,
                null,
                [],
                false,
                playerList.Reason);

        return new ServerMetricsDto(metrics, playersDto, timeProvider.GetUtcNow());
    }

    public async Task<ServerMetricHistoryDto> GetHistoryAsync(
        Guid ownerUserId,
        Guid serverId,
        string metric,
        int hours,
        CancellationToken cancellationToken)
    {
        if (metric != PlayerCountMetric)
        {
            throw Invalid("metric_not_supported", "Only the player-count history is recorded.", "metric");
        }

        if (hours is < 1 or > MaxHistoryHours)
        {
            throw Invalid("range_invalid", $"The range must be between 1 and {MaxHistoryHours} hours.", "hours");
        }

        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        var feature = capabilities.Evaluate(context, FeatureKeys.PlayerHistory);
        var to = timeProvider.GetUtcNow();
        var from = to.AddHours(-hours);
        var points = feature.Availability is FeatureAvailability.Available or FeatureAvailability.Unavailable
            ? await repository.GetMetricSamplesAsync(serverId, metric, from, to, cancellationToken)
            : [];

        return new ServerMetricHistoryDto(
            metric,
            "Players online",
            "players",
            from,
            to,
            (int)options.PlayerHistoryInterval.TotalSeconds,
            feature.Availability,
            feature.Availability == FeatureAvailability.Available
                ? points.Count == 0 ? "No observations were recorded in this range yet. Samples are recorded while the server runs." : null
                : feature.Reason,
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

        var clean = Sanitize(output);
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
                feature.Availability == FeatureAvailability.Available
                    ? "This server's image (itzg/minecraft-server) applies its settings to server.properties on every start."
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
                    Configuration = JsonDocument.Parse(serialized).RootElement.Clone()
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
        if (request.WarnPlayers)
        {
            if (request.Mode != ShutdownMode.Graceful)
            {
                throw Invalid("countdown_requires_graceful", "A countdown is only available for a graceful shutdown.", "warnPlayers");
            }

            capabilities.Require(context, FeatureKeys.GracefulShutdown);
            capabilities.Require(context, FeatureKeys.GameCommands);
        }

        return await lifecycle.AcceptAsync(
            new ServerOperationCommand(
                ownerUserId,
                serverId,
                type,
                request.IdempotencyKey,
                new ServerOperationPayload { Mode = request.Mode, WarnPlayers = request.WarnPlayers }.Serialize()),
            cancellationToken);
    }

    public async Task CancelOperationAsync(
        Guid ownerUserId,
        Guid serverId,
        Guid operationId,
        CancellationToken cancellationToken) =>
        await lifecycleRepository.RequestCancellationAsync(ownerUserId, serverId, operationId, cancellationToken);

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
            new ServerRuntimeReference(
                card.Id,
                card.HostingMode,
                card.RuntimeId,
                ServerReadiness.From(monitorRegistry.Parse(card.MonitoringConfigurationJson).Configuration)),
            service,
            options,
            logger);
    }

    // Removes formatting codes and control characters other than line breaks.
    private string Sanitize(string output)
    {
        var text = FormattingCodePattern().Replace(output, string.Empty);
        var builder = new StringBuilder(Math.Min(text.Length, options.MaxConsoleOutputCharacters));
        foreach (var character in text)
        {
            if (builder.Length >= options.MaxConsoleOutputCharacters)
            {
                break;
            }

            if (character == '\n' || !char.IsControl(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString().TrimEnd();
    }

    private static ServerFeatureDto? Find(IReadOnlyList<ServerFeatureDto> features, string key) =>
        features.FirstOrDefault(item => item.Key == key);

    private static ServerRequestException Invalid(string code, string message, string property) =>
        new(ServerRequestFailureKind.Validation, code, message, [new ServerIssue(code, message, property)]);

    private static ServerRequestException Unavailable(string message) =>
        new(ServerRequestFailureKind.Conflict, "feature_unavailable", message);
}
