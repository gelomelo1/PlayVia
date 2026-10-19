using Microsoft.EntityFrameworkCore;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Games;

public sealed class ServerDefinitionRepository(
    PlayViaDbContext database) : IServerDefinitionRepository
{
    public async Task<ServerDefinitionDetailsEntry?> GetPublicDetailsAsync(
        Guid gameId,
        Guid serverDefinitionId,
        CancellationToken cancellationToken)
    {
        var definition = await database.ServerDefinitions
            .AsNoTracking()
            .Where(item =>
                item.Id == serverDefinitionId &&
                item.GameId == gameId &&
                item.Game.IsActive &&
                item.Status == ServerDefinitionStatus.Published &&
                item.Visibility == ServerDefinitionVisibility.Public &&
                database.ServerDefinitionVersions.Any(version =>
                    version.ServerDefinitionId == item.Id &&
                    version.Status == ServerDefinitionVersionStatus.Published &&
                    version.ArtifactId != null &&
                    version.PublishedAt != null &&
                    version.ResolvedManifestJson != null))
            .Select(item => new
            {
                item.Id,
                item.GameId,
                GameExternalProvider = item.Game.ExternalProvider,
                GameExternalId = item.Game.ExternalGameId,
                item.Name,
                item.Description,
                Publisher = item.PublisherType == PublisherType.Platform
                    ? "PlayVia"
                    : item.OwnerUser.DisplayName,
                item.PublisherType,
                item.Status,
                item.Visibility
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (definition is null)
        {
            return null;
        }

        var versions = await database.ServerDefinitionVersions
            .AsNoTracking()
            .Where(version =>
                version.ServerDefinitionId == serverDefinitionId &&
                version.Status == ServerDefinitionVersionStatus.Published &&
                version.ArtifactId != null &&
                version.PublishedAt != null &&
                version.ResolvedManifestJson != null)
            .OrderByDescending(version => version.PublishedAt)
            .ThenBy(version => version.Id)
            .Select(version => new ServerDefinitionVersionDetailsEntry(
                version.Id,
                version.Version,
                version.ChangeNotes,
                version.Status,
                version.PublishedAt!.Value,
                version.ManifestSchemaVersion,
                version.Tags))
            .ToListAsync(cancellationToken);

        return new ServerDefinitionDetailsEntry(
            definition.Id,
            definition.GameId,
            definition.GameExternalProvider,
            definition.GameExternalId,
            definition.Name,
            definition.Description,
            definition.Publisher,
            definition.PublisherType,
            definition.Status,
            definition.Visibility,
            versions);
    }
}
