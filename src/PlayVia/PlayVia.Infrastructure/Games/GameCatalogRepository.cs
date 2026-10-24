using Microsoft.EntityFrameworkCore;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Domain.Validations;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Games;

public sealed class GameCatalogRepository(
    PlayViaDbContext database) : IGameCatalogRepository
{
    public async Task<CreateServerGameEntry?> GetCreateServerDataByGameAsync(
        Guid gameId,
        CancellationToken cancellationToken)
    {
        var game = await database.Games
            .AsNoTracking()
            .Where(item => item.Id == gameId && item.IsActive)
            .Select(item => new
            {
                item.Id,
                item.ExternalProvider,
                item.ExternalGameId
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (game is null)
        {
            return null;
        }

        var definitions = await database.ServerDefinitions
            .AsNoTracking()
            .Where(item =>
                item.GameId == gameId &&
                item.Status == ServerDefinitionStatus.Published &&
                item.Visibility == ServerDefinitionVisibility.Public &&
                SelectableVersions().Any(version =>
                    version.ServerDefinitionId == item.Id))
            .OrderBy(item => item.Id)
            .Select(item => new
            {
                item.Id,
                item.GameId,
                item.Name,
                item.Description,
                Publisher = item.PublisherType == PublisherType.Platform
                    ? "PlayVia"
                    : item.OwnerUser.DisplayName,
                item.PublisherType,
                item.Status
            })
            .ToListAsync(cancellationToken);

        var definitionIds = definitions.Select(item => item.Id).ToArray();
        var versions = definitionIds.Length == 0
            ? new List<WizardVersionRow>()
            : await SelectableVersions()
                .Where(item => definitionIds.Contains(item.ServerDefinitionId))
                .OrderBy(item => item.ServerDefinitionId)
                .ThenByDescending(item => item.PublishedAt)
                .ThenBy(item => item.Id)
                .Select(item => new WizardVersionRow(
                    item.ServerDefinitionId,
                    new CreateServerVersionEntry(
                        item.Id,
                        item.Version,
                        item.ChangeNotes,
                        item.Status,
                        item.PublishedAt!.Value,
                        item.ManifestSchemaVersion,
                        item.Tags,
                        item.UserManifestJson)))
                .ToListAsync(cancellationToken);
        var versionsByDefinition = versions
            .GroupBy(item => item.ServerDefinitionId)
            .ToDictionary(group => group.Key, group => group.Select(item => item.Entry).ToArray());

        return new CreateServerGameEntry(
            game.Id,
            game.ExternalProvider,
            game.ExternalGameId,
            definitions.Select(item => new CreateServerDefinitionEntry(
                item.Id,
                item.GameId,
                item.Name,
                item.Description,
                item.Publisher,
                item.PublisherType,
                item.Status,
                versionsByDefinition.GetValueOrDefault(item.Id, []))).ToArray());
    }

    public async Task<IReadOnlyList<GameCatalogEntry>> GetActiveGamesAsync(
        CancellationToken cancellationToken)
    {
        var games = await CreateActiveGamesQuery()
            .ToListAsync(cancellationToken);
        if (games.Count == 0)
        {
            return games;
        }

        var gameIds = games.Select(game => game.Id).ToArray();
        var publishedVersions = await (
            from version in database.ServerDefinitionVersions.AsNoTracking()
            join definition in database.ServerDefinitions.AsNoTracking()
                on version.ServerDefinitionId equals definition.Id
            where gameIds.Contains(definition.GameId) &&
                  definition.Status == ServerDefinitionStatus.Published &&
                  definition.Visibility == ServerDefinitionVisibility.Public &&
                  version.Status == ServerDefinitionVersionStatus.Published &&
                  version.Files.Any() &&
                  version.PublishedAt != null &&
                  version.ResolvedManifestJson != null
            select new
            {
                definition.GameId,
                version.Version,
                PublishedAt = version.PublishedAt!.Value,
                version.Tags
            })
            .ToListAsync(cancellationToken);

        var versionsByGame = publishedVersions
            .GroupBy(version => version.GameId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .GroupBy(version => version.Version)
                    .Select(versionGroup => new
                    {
                        Version = versionGroup.Key,
                        PublishedAt = versionGroup.Max(version => version.PublishedAt)
                    })
                    .OrderByDescending(version => version.PublishedAt)
                    .ThenBy(version => version.Version)
                    .Select(version => version.Version)
                    .ToArray());
        var supportedGameVersionsByGame = publishedVersions
            .GroupBy(version => version.GameId)
            .ToDictionary(
                group => group.Key,
                group => GameVersionTagPolicy.ExtractGameVersions(
                    group.SelectMany(version => version.Tags)));

        return games.Select(game => game with
        {
            Versions = versionsByGame.GetValueOrDefault(game.Id, []),
            SupportedGameVersions = supportedGameVersionsByGame.GetValueOrDefault(
                game.Id,
                [])
        }).ToArray();
    }

    public async Task<GameDetailsCatalogEntry?> GetActiveGameDetailsByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var game = await CreateActiveGamesQuery(id)
            .FirstOrDefaultAsync(cancellationToken);
        if (game is null)
        {
            return null;
        }

        var definitions = await database.ServerDefinitions
            .AsNoTracking()
            .Where(definition =>
                definition.GameId == id &&
                definition.Status == ServerDefinitionStatus.Published &&
                definition.Visibility == ServerDefinitionVisibility.Public &&
                database.ServerDefinitionVersions.Any(version =>
                    version.ServerDefinitionId == definition.Id &&
                    version.Status == ServerDefinitionVersionStatus.Published &&
                    version.Files.Any() &&
                    version.PublishedAt != null &&
                    version.ResolvedManifestJson != null))
            .OrderBy(definition => definition.Id)
            .Select(definition => new
            {
                definition.Id,
                definition.Name,
                definition.Description,
                Publisher = definition.PublisherType == PublisherType.Platform
                    ? "PlayVia"
                    : definition.OwnerUser.DisplayName,
                definition.PublisherType,
                definition.Status,
                definition.Visibility
            })
            .ToListAsync(cancellationToken);

        var definitionIds = definitions
            .Select(definition => definition.Id)
            .ToArray();
        var versions = definitionIds.Length == 0
            ? new List<PublishedVersionRow>()
            : await database.ServerDefinitionVersions
                .AsNoTracking()
                .Where(version =>
                    definitionIds.Contains(version.ServerDefinitionId) &&
                    version.Status == ServerDefinitionVersionStatus.Published &&
                    version.Files.Any() &&
                    version.PublishedAt != null &&
                    version.ResolvedManifestJson != null)
                .OrderByDescending(version => version.PublishedAt)
                .ThenBy(version => version.Id)
                .Select(version => new PublishedVersionRow(
                    version.ServerDefinitionId,
                    new PublishedVersionCatalogEntry(
                        version.Id,
                        version.Version,
                        version.PublishedAt!.Value),
                    version.Tags))
                .ToListAsync(cancellationToken);
        var versionsByDefinition = versions
            .GroupBy(version => version.ServerDefinitionId)
            .ToDictionary(
                group => group.Key,
                group => group.ToArray());

        var catalogDefinitions = definitions.Select(definition =>
        {
            var publishedVersionRows = versionsByDefinition.GetValueOrDefault(
                definition.Id,
                []);
            var publishedVersions = publishedVersionRows
                .Select(version => version.Entry)
                .ToArray();
            return new ServerDefinitionCatalogEntry(
                definition.Id,
                definition.Name,
                definition.Description,
                definition.Publisher,
                definition.PublisherType,
                definition.Status,
                definition.Visibility,
                publishedVersions.Length,
                GameVersionTagPolicy.ExtractGameVersions(
                    publishedVersionRows.SelectMany(version => version.Tags)),
                GameVersionTagPolicy.ExtractOtherTags(
                    publishedVersionRows.SelectMany(version => version.Tags)),
                publishedVersions[0]);
        }).ToArray();

        var supportedGameVersions = GameVersionTagPolicy.ExtractGameVersions(
            catalogDefinitions.SelectMany(
                definition => definition.SupportedGameVersions));
        return new GameDetailsCatalogEntry(
            game with { SupportedGameVersions = supportedGameVersions },
            catalogDefinitions);
    }

    private sealed record PublishedVersionRow(
        Guid ServerDefinitionId,
        PublishedVersionCatalogEntry Entry,
        IReadOnlyList<string> Tags);

    private IQueryable<ServerDefinitionVersion> SelectableVersions() =>
        database.ServerDefinitionVersions
            .AsNoTracking()
            .Where(version =>
                version.Status == ServerDefinitionVersionStatus.Published &&
                version.Files.Any() &&
                version.PublishedAt != null &&
                version.ResolvedManifestJson != null);

    private sealed record WizardVersionRow(
        Guid ServerDefinitionId,
        CreateServerVersionEntry Entry);

    private IQueryable<GameCatalogEntry> CreateActiveGamesQuery(Guid? id = null)
    {
        var publicDefinitions = database.ServerDefinitions
            .Where(definition =>
                definition.Status == ServerDefinitionStatus.Published &&
                definition.Visibility == ServerDefinitionVisibility.Public &&
                database.ServerDefinitionVersions.Any(version =>
                    version.ServerDefinitionId == definition.Id &&
                    version.Status == ServerDefinitionVersionStatus.Published &&
                    version.Files.Any() &&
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
                game.Id,
                game.ExternalProvider,
                game.ExternalGameId,
                publicDefinitions.Count(definition =>
                    definition.GameId == game.Id &&
                    definition.PublisherType == PublisherType.Platform),
                publicDefinitions.Count(definition =>
                    definition.GameId == game.Id &&
                    definition.PublisherType == PublisherType.Community),
                Array.Empty<string>(),
                Array.Empty<string>()));
    }
}
