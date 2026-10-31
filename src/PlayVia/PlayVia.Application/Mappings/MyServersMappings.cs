using System.Text.Json;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Domain.Validations;

namespace PlayVia.Application.Mappings;

public static class MyServersMappings
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    // Billing does not exist yet; the value is labelled as a placeholder.
    public static readonly MonthlyCostEstimateDto PlaceholderCost = new(
        0m,
        "USD",
        true,
        "Billing is not available yet; this is a placeholder, not a real cost.");

    // An active operation describes the transition in progress; otherwise the
    // observed runtime state is shown. A transitional runtime state without an
    // active operation means the outcome is unverified.
    public static ServerLifecycleStatus Status(ServerCardEntry entry)
    {
        if (entry.LatestOperation is { Status: ServerOperationStatus.Pending or ServerOperationStatus.Running } active)
        {
            return active.Type switch
            {
                ServerOperationType.Create => ServerLifecycleStatus.Creating,
                ServerOperationType.Start => ServerLifecycleStatus.Starting,
                ServerOperationType.Restart => ServerLifecycleStatus.Restarting,
                ServerOperationType.Stop => ServerLifecycleStatus.Stopping,
                ServerOperationType.Delete => ServerLifecycleStatus.Deleting,
                ServerOperationType.UpdateConfiguration or ServerOperationType.ManageMods or
                    ServerOperationType.ManageWorlds or ServerOperationType.UpdateMotd => ServerLifecycleStatus.Updating,
                _ => ServerLifecycleStatus.Unknown
            };
        }

        return entry.RuntimeState switch
        {
            ServerRuntimeState.Running => ServerLifecycleStatus.Running,
            ServerRuntimeState.Stopped => ServerLifecycleStatus.Stopped,
            ServerRuntimeState.Failed => ServerLifecycleStatus.Failed,
            _ => ServerLifecycleStatus.Unknown
        };
    }

    public static long? UptimeSeconds(ServerCardEntry entry, ServerLifecycleStatus status, DateTimeOffset now) =>
        status is ServerLifecycleStatus.Running or ServerLifecycleStatus.Stopping or ServerLifecycleStatus.Restarting
            or ServerLifecycleStatus.Updating &&
        entry.RunningSince is { } since
            ? Math.Max(0, (long)(now - since).TotalSeconds)
            : null;

    public static ServerActionsDto Actions(ServerCardEntry entry)
    {
        var active = entry.LatestOperation?.Status is ServerOperationStatus.Pending or ServerOperationStatus.Running;
        var instance = new ServerInstance
        {
            DesiredState = entry.DesiredState,
            RuntimeState = entry.RuntimeState,
            RuntimeId = entry.RuntimeId,
            DeletedAt = entry.DeletedAt,
            MaintenanceSince = entry.MaintenanceSince
        };

        return new ServerActionsDto(
            ServerLifecyclePolicy.GetRejection(instance, ServerOperationType.Start, active) is null,
            ServerLifecyclePolicy.GetRejection(instance, ServerOperationType.Stop, active) is null,
            ServerLifecyclePolicy.GetRejection(instance, ServerOperationType.Delete, active) is null,
            ServerLifecyclePolicy.GetRejection(instance, ServerOperationType.Restart, active) is null,
            ServerLifecyclePolicy.GetRejection(instance, ServerOperationType.StartMaintenance, active) is null,
            ServerLifecyclePolicy.GetRejection(instance, ServerOperationType.StopMaintenance, active) is null);
    }

    public static ServerOperationProgressDto ToProgress(ServerOperationEntry operation) =>
        new(
            operation.Id,
            operation.Type,
            operation.Status,
            operation.Stage,
            string.IsNullOrEmpty(operation.StageCode) ? ServerOperationStages.Code(operation.Stage) : operation.StageCode,
            string.IsNullOrEmpty(operation.StatusMessage)
                ? ServerOperationStages.Message(operation.Type, operation.Stage)
                : operation.StatusMessage,
            ServerOperationStages.Steps(
                operation.Type, operation.Status, operation.Stage, ServerOperationPayload.Parse(operation.PayloadJson)),
            operation.ErrorCode,
            operation.ErrorMessage,
            ParseIssues(operation.IssuesJson),
            operation.CreatedAt,
            operation.StartedAt,
            operation.UpdatedAt ?? operation.CreatedAt,
            operation.CompletedAt,
            operation.Status is ServerOperationStatus.Pending or ServerOperationStatus.Running ? operation.ScheduledFor : null,
            ServerOperationResult.Notes(operation.ResultJson));

    public static ServerCardDto ToCard(
        ServerCardEntry entry,
        ExternalGameMetadata? game,
        ServerMonitoringSnapshot monitoring,
        DateTimeOffset now)
    {
        var status = Status(entry);
        var latest = entry.LatestOperation;
        return new ServerCardDto(
            entry.Id,
            entry.Name,
            ToGame(entry.GameId, game),
            new ServerDefinitionInfoDto(
                entry.ServerDefinitionId,
                entry.ServerDefinitionName,
                entry.ServerDefinitionVersionId,
                entry.Version),
            entry.HostingMode,
            entry.DesiredState,
            entry.RuntimeState,
            status,
            UptimeSeconds(entry, status, now),
            latest is { Status: ServerOperationStatus.Pending or ServerOperationStatus.Running } ? ToProgress(latest) : null,
            latest is { Status: ServerOperationStatus.Failed or ServerOperationStatus.Cancelled } ? ToProgress(latest) : null,
            Actions(entry),
            ToMonitoring(monitoring),
            entry.CreatedAt,
            latest is { Status: ServerOperationStatus.Succeeded } &&
            ServerOperationResult.Notes(latest.ResultJson).Count > 0
                ? ToProgress(latest)
                : null,
            entry.MaintenanceSince);
    }

    public static ServerGameDto ToGame(Guid gameId, ExternalGameMetadata? game) =>
        new(gameId, game?.Name ?? string.Empty, game?.CoverImage ?? string.Empty);

    public static ServerMonitoringDto ToMonitoring(ServerMonitoringSnapshot snapshot)
    {
        var container = snapshot.Container;
        var observation = container.Observation;
        var primary = observation?.Services.FirstOrDefault(service => service.IsRunning)
            ?? observation?.Services.FirstOrDefault();
        var game = snapshot.Game;

        return new ServerMonitoringDto(
            new ContainerMonitoringDto(
                container.Availability,
                container.Message,
                observation is null ? null : observation.AnyRunning,
                primary is null ? null : primary.Health.ToString().ToLowerInvariant(),
                observation?.Usage?.CpuPercent,
                observation?.Usage?.MemoryUsageBytes,
                observation?.Usage?.MemoryLimitBytes,
                container.ObservedAt),
            new GameMonitoringDto(
                game.Availability,
                game.Message,
                snapshot.GameMonitorType,
                game.OnlinePlayers,
                game.MaxPlayers,
                game.Version,
                game.Protocol,
                game.Motd,
                game.ResponseTimeMs,
                game.ObservedAt));
    }

    public static IReadOnlyList<ServerIssue> ParseIssues(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<ServerIssue>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
