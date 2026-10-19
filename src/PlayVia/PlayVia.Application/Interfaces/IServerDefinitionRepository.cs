using PlayVia.Application.Dtos.Games;

namespace PlayVia.Application.Interfaces;

public interface IServerDefinitionRepository
{
    Task<ServerDefinitionDetailsEntry?> GetPublicDetailsAsync(
        Guid gameId,
        Guid serverDefinitionId,
        CancellationToken cancellationToken);
}
