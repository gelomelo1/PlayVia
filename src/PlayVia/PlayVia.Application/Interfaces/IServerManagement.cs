using PlayVia.Application.Dtos.Servers;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Interfaces;

// The server details page: details, live statistics, resource usage and
// metric history, the game console, managed configuration and shutdown
// options. Every method is scoped to the owner; another owner's server
// behaves exactly like a missing one.
public interface IServerManagementService
{
    Task<ServerDetailsDto?> GetDetailsAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);

    // Every query-type adapter feature with its live (or latest recorded) value.
    Task<ServerLiveStatisticsDto> GetStatisticsAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);

    // The latest CPU and memory measurement of the server's containers.
    Task<ServerResourceUsageDto> GetResourceUsageAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);

    Task<ServerMetricHistoryDto> GetHistoryAsync(
        Guid ownerUserId,
        Guid serverId,
        string metric,
        int hours,
        CancellationToken cancellationToken);

    // One game console command (used by the real-time console session).
    Task<ConsoleCommandResultDto> ExecuteCommandAsync(
        Guid ownerUserId,
        Guid serverId,
        ConsoleCommandRequest request,
        CancellationToken cancellationToken);

    Task<ServerConfigurationDto> GetConfigurationAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);

    Task<ServerOperationAcceptedDto> UpdateConfigurationAsync(
        Guid ownerUserId,
        Guid serverId,
        UpdateServerConfigurationRequest request,
        CancellationToken cancellationToken);

    // Stop or Restart with a shutdown mode and optional countdown.
    Task<ServerOperationAcceptedDto> RequestShutdownAsync(
        Guid ownerUserId,
        Guid serverId,
        ServerOperationType type,
        ServerShutdownRequest request,
        CancellationToken cancellationToken);

    Task CancelOperationAsync(Guid ownerUserId, Guid serverId, Guid operationId, CancellationToken cancellationToken);

    // Starts or ends maintenance mode (StartMaintenance or StopMaintenance).
    Task<ServerOperationAcceptedDto> RequestMaintenanceAsync(
        Guid ownerUserId,
        Guid serverId,
        ServerOperationType type,
        string? idempotencyKey,
        CancellationToken cancellationToken);

    Task<ServerBackupsDto> GetBackupsAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);
}

// Administrative adapter features of a running server: kicking players,
// messages, whitelist, operators and the server log. Reads report the
// feature's availability instead of failing; changes require the feature.
public interface IServerAdministrationService
{
    Task<GameActionResultDto> KickAsync(Guid ownerUserId, Guid serverId, KickPlayerRequest request, CancellationToken cancellationToken);

    Task<GameActionResultDto> SendMessageAsync(Guid ownerUserId, Guid serverId, SendMessageRequest request, CancellationToken cancellationToken);

    Task<ServerWhitelistDto> GetWhitelistAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);

    Task<GameActionResultDto> ChangeWhitelistAsync(Guid ownerUserId, Guid serverId, WhitelistChangeRequest request, CancellationToken cancellationToken);

    Task<ServerOperatorsDto> GetOperatorsAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);

    Task<GameActionResultDto> ChangeOperatorAsync(Guid ownerUserId, Guid serverId, OperatorChangeRequest request, CancellationToken cancellationToken);

    Task<ServerLogDto> GetLogAsync(Guid ownerUserId, Guid serverId, int lines, CancellationToken cancellationToken);
}

// The message of the day: read from the server's configuration file (and,
// while it runs, from what it reports), changed by a tracked operation that
// restarts a running server with the owner's restart choice.
public interface IServerMotdService
{
    Task<ServerMotdDto> GetAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);

    Task<ServerOperationAcceptedDto> UpdateAsync(
        Guid ownerUserId,
        Guid serverId,
        UpdateMotdRequest request,
        CancellationToken cancellationToken);
}

// Mods and worlds in a server's persistent storage.
public interface IServerContentService
{
    Task<ServerModsDto> GetModsAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);

    // The archive stream is caller-owned, readable and seekable.
    Task<ContentUploadAcceptedDto> UploadModsAsync(
        Guid ownerUserId,
        Guid serverId,
        Stream archive,
        CancellationToken cancellationToken);

    Task<ServerOperationAcceptedDto> ChangeModAsync(
        Guid ownerUserId,
        Guid serverId,
        bool activate,
        ModChangeRequest request,
        CancellationToken cancellationToken);

    Task<ServerWorldsDto> GetWorldsAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);

    Task<ContentUploadAcceptedDto> UploadWorldAsync(
        Guid ownerUserId,
        Guid serverId,
        string name,
        Stream archive,
        CancellationToken cancellationToken);

    Task<ServerOperationAcceptedDto> ActivateWorldAsync(
        Guid ownerUserId,
        Guid serverId,
        WorldActivationRequest request,
        CancellationToken cancellationToken);

    // Removes a staged mod or world; the server keeps running.
    Task<ServerOperationAcceptedDto> DeleteStagedAsync(
        Guid ownerUserId,
        Guid serverId,
        ServerOperationType type,
        StagedContentDeletionRequest request,
        CancellationToken cancellationToken);
}

public interface IServerManagementRepository
{
    // The owned, non-deleted server with its version's adapter contract.
    Task<ServerManagementContext?> GetContextAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<MetricPointDto>> GetMetricSamplesAsync(
        Guid serverId,
        string metric,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    Task<MetricPointDto?> GetLatestMetricSampleAsync(
        Guid serverId,
        string metric,
        CancellationToken cancellationToken);

    // Running servers without any sample newer than sampledBefore.
    Task<IReadOnlyList<MetricSamplingCandidate>> GetSamplingCandidatesAsync(
        DateTimeOffset sampledBefore,
        int maxServers,
        CancellationToken cancellationToken);

    Task AddMetricSamplesAsync(
        IReadOnlyList<MetricSample> samples,
        CancellationToken cancellationToken);

    Task<int> DeleteMetricSamplesAsync(DateTimeOffset olderThan, int maxRows, CancellationToken cancellationToken);
}

// Backups are a mock: records state that a backup was requested; no data is
// copied and nothing can be restored. A real service replaces this interface's
// implementation without changing callers.
public interface IServerBackupService
{
    bool IsMock { get; }

    Task<Guid> CreateAsync(Guid serverId, Guid? operationId, string reason, CancellationToken cancellationToken);

    Task<IReadOnlyList<ServerBackupDto>> ListAsync(Guid serverId, CancellationToken cancellationToken);
}

// Durable staging of validated content uploads until their operation copies
// them into the server's storage. Directories are named by upload ID only.
public interface IServerUploadStore
{
    Task<IWorkspaceDirectory> CreateAsync(Guid uploadId, CancellationToken cancellationToken);

    Task<IWorkspaceDirectory?> OpenAsync(Guid uploadId, CancellationToken cancellationToken);

    // Idempotent.
    Task DeleteAsync(Guid uploadId, CancellationToken cancellationToken);
}

// Records CPU and memory of running servers and the player count of servers
// that verified player history.
public interface IServerMetricSamplingJob
{
    Task ExecuteAsync(CancellationToken cancellationToken);
}
