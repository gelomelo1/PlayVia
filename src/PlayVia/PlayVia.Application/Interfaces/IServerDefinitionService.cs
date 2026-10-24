using PlayVia.Application.Dtos.Games;

namespace PlayVia.Application.Interfaces;

public interface IServerDefinitionService
{
    Task<ServerDefinitionDetailsDto?> GetDetailsAsync(
        Guid gameId,
        Guid serverDefinitionId,
        CancellationToken cancellationToken);

    Task<CreateServerWithDefinitionDto?> GetCreateServerDataAsync(
        Guid gameId,
        Guid serverDefinitionId,
        CancellationToken cancellationToken);

    Task<CreateServerWithVersionDto?> GetCreateServerDataByVersionAsync(
        Guid gameId,
        Guid serverDefinitionId,
        Guid versionId,
        CancellationToken cancellationToken);
}
