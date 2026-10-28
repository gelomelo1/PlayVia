using PlayVia.Application.Dtos.Servers;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Interfaces;

// The server details page: details, live and historical metrics, the game
// console, managed configuration and shutdown options. Every method is
// scoped to the owner; another owner's server behaves exactly like a missing one.
public interface IServerManagementService
{
    Task<ServerDetailsDto?> GetDetailsAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);

    Task<ServerMetricsDto> GetMetricsAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);

    Task<ServerMetricHistoryDto> GetHistoryAsync(
        Guid ownerUserId,
        Guid serverId,
        string metric,
        int hours,
        CancellationToken cancellationToken);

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

    Task<ServerBackupsDto> GetBackupsAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken);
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

    // Running servers whose version verified the feature and whose newest
    // sample of the metric is older than sampledBefore (or missing).
    Task<IReadOnlyList<ServerMonitorRequest>> GetSamplingCandidatesAsync(
        string featureKey,
        string metric,
        DateTimeOffset sampledBefore,
        int maxServers,
        CancellationToken cancellationToken);

    Task AddMetricSamplesAsync(
        string metric,
        IReadOnlyList<(Guid ServerId, DateTimeOffset ObservedAt, double Value)> samples,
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

// Records the player count of running servers that verified player history.
public interface IPlayerHistoryJob
{
    Task ExecuteAsync(CancellationToken cancellationToken);
}
