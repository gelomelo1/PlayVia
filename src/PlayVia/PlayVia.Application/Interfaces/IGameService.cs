using PlayVia.Application.Dtos.Games;

namespace PlayVia.Application.Interfaces;

public interface IGameService
{
    Task<IReadOnlyList<GameSummaryDto>> GetAllAsync(
        CancellationToken cancellationToken);

    Task<GameDetailsDto?> GetDetailsByIdAsync(
        Guid id,
        CancellationToken cancellationToken);

    Task<CreateServerWithGameDto?> GetCreateServerDataAsync(
        Guid gameId,
        CancellationToken cancellationToken);
}
