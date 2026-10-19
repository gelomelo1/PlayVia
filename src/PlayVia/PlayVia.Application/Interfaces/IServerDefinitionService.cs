using PlayVia.Application.Dtos.Games;

namespace PlayVia.Application.Interfaces;

public interface IServerDefinitionService
{
    Task<ServerDefinitionDetailsDto?> GetDetailsAsync(
        Guid gameId,
        Guid serverDefinitionId,
        CancellationToken cancellationToken);
}
