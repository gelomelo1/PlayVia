using PlayVia.Application.Dtos.Games;

namespace PlayVia.Application.Interfaces;

public interface IGameCatalogRepository
{
    Task<IReadOnlyList<GameCatalogEntry>> GetActiveGamesAsync(
        CancellationToken cancellationToken);

    Task<GameDetailsCatalogEntry?> GetActiveGameDetailsByIdAsync(
        Guid id,
        CancellationToken cancellationToken);

    Task<CreateServerGameEntry?> GetCreateServerDataByGameAsync(
        Guid gameId,
        CancellationToken cancellationToken);
}
