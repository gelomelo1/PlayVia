using PlayVia.Application.Dtos.Games;

namespace PlayVia.Application.Interfaces;

public interface IServerDefinitionRepository
{
    Task<ServerDefinitionDetailsEntry?> GetPublicDetailsAsync(
        Guid gameId,
        Guid serverDefinitionId,
        CancellationToken cancellationToken);

    Task<CreateServerGameEntry?> GetCreateServerDataByDefinitionAsync(
        Guid gameId,
        Guid serverDefinitionId,
        CancellationToken cancellationToken);

    Task<CreateServerGameEntry?> GetCreateServerDataByVersionAsync(
        Guid gameId,
        Guid serverDefinitionId,
        Guid versionId,
        CancellationToken cancellationToken);
}
