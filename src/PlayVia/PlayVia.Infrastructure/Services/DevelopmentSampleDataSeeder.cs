using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Services;

public static class DevelopmentSampleDataSeeder
{
    private static readonly Guid GameId =
        Guid.Parse("0199EF20-0000-7000-8000-000000000002");
    private static readonly Guid DefinitionId =
        Guid.Parse("0199EF20-0000-7000-8000-000000000003");
    private static readonly Guid ArtifactId =
        Guid.Parse("0199EF20-0000-7000-8000-000000000004");
    private static readonly Guid VersionId =
        Guid.Parse("0199EF20-0000-7000-8000-000000000005");
    private const string ExternalProvider = "igdb";
    private const string ExternalGameId = "121";
    private const string ArtifactStorageKey = "development/sample-server-artifact";

    public static async Task EnsureExistsAsync(
        PlayViaDbContext database,
        CancellationToken cancellationToken = default)
    {
        var game = await database.Games
            .SingleOrDefaultAsync(
                item => item.ExternalProvider == ExternalProvider
                    && item.ExternalGameId == ExternalGameId,
                cancellationToken);
        if (game is null)
        {
            game = new Game
            {
                Id = GameId,
                ExternalProvider = ExternalProvider,
                ExternalGameId = ExternalGameId,
                IsActive = true
            };
            database.Games.Add(game);
        }
        else
        {
            game.IsActive = true;
        }

        await database.SaveChangesAsync(cancellationToken);

        var artifact = await database.Artifacts
            .SingleOrDefaultAsync(item => item.Id == ArtifactId, cancellationToken);
        if (artifact is null)
        {
            artifact = new Artifact
            {
                Id = ArtifactId,
                Sha256 = Convert.ToHexString(
                    SHA256.HashData(Encoding.UTF8.GetBytes(ArtifactStorageKey)))
                    .ToLowerInvariant(),
                StorageKey = ArtifactStorageKey,
                SizeBytes = 0
            };
            database.Artifacts.Add(artifact);
            await database.SaveChangesAsync(cancellationToken);
        }

        var definition = await database.ServerDefinitions
            .SingleOrDefaultAsync(item => item.Id == DefinitionId, cancellationToken);
        if (definition is null)
        {
            definition = new ServerDefinition
            {
                Id = DefinitionId,
                OwnerUserId = PlatformUserProvisioner.UserId,
                GameId = game.Id,
                Name = "Development Sample Server",
                Slug = "development-sample-server",
                Description = "A development-only sample server definition.",
                PublisherType = PublisherType.Platform,
                Visibility = ServerDefinitionVisibility.Public,
                Status = ServerDefinitionStatus.Published
            };
            database.ServerDefinitions.Add(definition);
            await database.SaveChangesAsync(cancellationToken);
        }

        var versionExists = await database.ServerDefinitionVersions
            .AnyAsync(item => item.Id == VersionId, cancellationToken);
        if (versionExists)
        {
            return;
        }

        database.ServerDefinitionVersions.Add(new ServerDefinitionVersion
        {
            Id = VersionId,
            ServerDefinitionId = definition.Id,
            Version = "0.1.0-dev",
            ChangeNotes = "Development sample version.",
            Status = ServerDefinitionVersionStatus.Published,
            UserManifestJson = "{}",
            ResolvedManifestJson = "{}",
            ArtifactId = artifact.Id,
            PublishedAt = DateTimeOffset.UtcNow
        });
        await database.SaveChangesAsync(cancellationToken);
    }
}
