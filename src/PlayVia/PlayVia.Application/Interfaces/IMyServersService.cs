using PlayVia.Application.Dtos.Servers;

namespace PlayVia.Application.Interfaces;

public interface IMyServersService
{
    Task<MyServersOverviewDto> GetOverviewAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken);

    Task<ServerCardDto?> GetServerAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken);

    // The progress and outcome of one of the server's operations, also after it finished.
    Task<ServerOperationProgressDto?> GetOperationAsync(
        Guid ownerUserId,
        Guid serverId,
        Guid operationId,
        CancellationToken cancellationToken);
}

// Drafts never create infrastructure; launching goes through IServerLifecycleService.
public interface IServerDraftService
{
    Task<IReadOnlyList<ServerDraftDto>> ListAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken);

    Task<ServerDraftDto?> GetAsync(
        Guid ownerUserId,
        Guid draftId,
        CancellationToken cancellationToken);

    Task<ServerDraftDto> CreateAsync(
        Guid ownerUserId,
        SaveServerDraftRequest request,
        CancellationToken cancellationToken);

    Task<ServerDraftDto> UpdateAsync(
        Guid ownerUserId,
        Guid draftId,
        SaveServerDraftRequest request,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        Guid ownerUserId,
        Guid draftId,
        CancellationToken cancellationToken);
}
