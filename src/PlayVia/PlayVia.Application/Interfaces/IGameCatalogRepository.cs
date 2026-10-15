using PlayVia.Application.Dtos.Games;

namespace PlayVia.Application.Interfaces;

public interface IGameCatalogRepository
{
    Task<IReadOnlyList<GameCatalogEntry>> GetActiveGamesAsync(
        CancellationToken cancellationToken);

    Task<GameCatalogEntry?> GetActiveGameByIdAsync(
        Guid id,
        CancellationToken cancellationToken);
}
