using Microsoft.EntityFrameworkCore;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Games;

public sealed class ServerDefinitionRepository(
    PlayViaDbContext database) : IServerDefinitionRepository
{
    public async Task<CreateServerGameEntry?> GetCreateServerDataByDefinitionAsync(
        Guid gameId,
        Guid serverDefinitionId,
        CancellationToken cancellationToken)
    {
        var definition = await CreateWizardDefinitionQuery(gameId, serverDefinitionId)
            .FirstOrDefaultAsync(cancellationToken);
        if (definition is null)
        {
            return null;
        }

        var versions = await SelectableVersions()
            .Where(version => version.ServerDefinitionId == serverDefinitionId)
            .OrderByDescending(version => version.PublishedAt)
            .ThenBy(version => version.Id)
            .Select(version => new CreateServerVersionEntry(
                version.Id,
                version.Version,
                version.ChangeNotes,
                version.Status,
                version.PublishedAt!.Value,
                version.ManifestSchemaVersion,
                version.Tags,
                version.UserManifestJson))
            .ToListAsync(cancellationToken);

        return ToCreateServerEntry(
            definition,
            versions);
    }

    public async Task<CreateServerGameEntry?> GetCreateServerDataByVersionAsync(
        Guid gameId,
        Guid serverDefinitionId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var definition = await CreateWizardDefinitionQuery(gameId, serverDefinitionId)
            .Where(item => SelectableVersions().Any(version =>
                version.ServerDefinitionId == item.Id &&
                version.Id == versionId))
            .FirstOrDefaultAsync(cancellationToken);
        if (definition is null)
        {
            return null;
        }

        var version = await SelectableVersions()
            .Where(item =>
                item.ServerDefinitionId == serverDefinitionId &&
                item.Id == versionId)
            .Select(item => new CreateServerVersionEntry(
                item.Id,
                item.Version,
                item.ChangeNotes,
                item.Status,
                item.PublishedAt!.Value,
                item.ManifestSchemaVersion,
                item.Tags,
                item.UserManifestJson))
            .FirstOrDefaultAsync(cancellationToken);
        if (version is null)
        {
            return null;
        }

        return ToCreateServerEntry(definition, [version]);
    }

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
                    version.Files.Any() &&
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
                version.Files.Any() &&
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

    private IQueryable<CreateServerDefinitionRow> CreateWizardDefinitionQuery(
        Guid gameId,
        Guid serverDefinitionId) =>
        database.ServerDefinitions
            .AsNoTracking()
            .Where(item =>
                item.Id == serverDefinitionId &&
                item.GameId == gameId &&
                item.Game.IsActive &&
                item.Status == ServerDefinitionStatus.Published &&
                item.Visibility == ServerDefinitionVisibility.Public &&
                SelectableVersions().Any(version =>
                    version.ServerDefinitionId == item.Id))
            .Select(item => new CreateServerDefinitionRow(
                item.GameId,
                item.Game.ExternalProvider,
                item.Game.ExternalGameId,
                item.Id,
                item.Name,
                item.Description,
                item.PublisherType == PublisherType.Platform
                    ? "PlayVia"
                    : item.OwnerUser.DisplayName,
                item.PublisherType,
                item.Status));

    private IQueryable<ServerDefinitionVersion> SelectableVersions() =>
        database.ServerDefinitionVersions
            .AsNoTracking()
            .Where(version =>
                version.Status == ServerDefinitionVersionStatus.Published &&
                version.Files.Any() &&
                version.PublishedAt != null &&
                version.ResolvedManifestJson != null);

    private static CreateServerGameEntry ToCreateServerEntry(
        CreateServerDefinitionRow definition,
        IReadOnlyList<CreateServerVersionEntry> versions) =>
        new(
            definition.GameId,
            definition.GameExternalProvider,
            definition.GameExternalId,
            [
                new CreateServerDefinitionEntry(
                    definition.Id,
                    definition.GameId,
                    definition.Name,
                    definition.Description,
                    definition.Publisher,
                    definition.PublisherType,
                    definition.Status,
                    versions)
            ]);

    private sealed record CreateServerDefinitionRow(
        Guid GameId,
        string GameExternalProvider,
        string GameExternalId,
        Guid Id,
        string Name,
        string Description,
        string Publisher,
        PublisherType PublisherType,
        ServerDefinitionStatus Status);
}
