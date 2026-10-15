using Microsoft.EntityFrameworkCore;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Games;

public sealed class GameCatalogRepository(
    PlayViaDbContext database) : IGameCatalogRepository
{
    public async Task<IReadOnlyList<GameCatalogEntry>> GetActiveGamesAsync(
        CancellationToken cancellationToken)
    {
        return await CreateActiveGamesQuery()
            .ToListAsync(cancellationToken);
    }

    public Task<GameCatalogEntry?> GetActiveGameByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        return CreateActiveGamesQuery(id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private IQueryable<GameCatalogEntry> CreateActiveGamesQuery(Guid? id = null)
    {
        var publicDefinitions = database.ServerDefinitions
            .Where(definition =>
                definition.Status == ServerDefinitionStatus.Published &&
                definition.Visibility == ServerDefinitionVisibility.Public &&
                database.ServerDefinitionVersions.Any(version =>
                    version.ServerDefinitionId == definition.Id &&
                    version.Status == ServerDefinitionVersionStatus.Published &&
                    version.ArtifactId != null &&
                    version.PublishedAt != null &&
                    version.ResolvedManifestJson != null));

        var games = database.Games
            .AsNoTracking()
            .Where(game => game.IsActive);
        if (id.HasValue)
        {
            games = games.Where(game => game.Id == id.Value);
        }

        return games
            .OrderBy(game => game.Id)
            .Select(game => new GameCatalogEntry(
                game,
                publicDefinitions.Count(definition =>
                    definition.GameId == game.Id &&
                    definition.PublisherType == PublisherType.Platform),
                publicDefinitions.Count(definition =>
                    definition.GameId == game.Id &&
                    definition.PublisherType == PublisherType.Community)));
    }
}
