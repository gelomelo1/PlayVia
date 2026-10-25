using Microsoft.EntityFrameworkCore;
using Npgsql;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Services;

// Persistence side of the upload pipeline. SaveVersionAsync is a single
// SaveChanges call, i.e. one database transaction: either the definition (when
// new), version, missing artifacts and every file mapping exist, or none do.
public sealed class VersionUploadRepository(
    PlayViaDbContext database,
    TimeProvider timeProvider) : IVersionUploadRepository
{
    private const int MaxSaveAttempts = 3;

    public async Task<TargetResolution> ResolveTargetAsync(
        Guid ownerUserId,
        Guid? serverDefinitionId,
        NewServerDefinitionData? newDefinition,
        string version,
        CancellationToken cancellationToken)
    {
        var issues = new List<UploadIssue>();
        long existingBytes = 0;

        if (serverDefinitionId is { } definitionId)
        {
            // Another owner's definition is reported exactly like a missing one.
            var owned = await database.ServerDefinitions
                .AsNoTracking()
                .AnyAsync(item => item.Id == definitionId && item.OwnerUserId == ownerUserId, cancellationToken);
            if (!owned)
            {
                issues.Add(new UploadIssue(
                    "target_not_found",
                    "The server definition was not found.",
                    Property: "serverDefinitionId"));
                return new TargetResolution(null, issues);
            }

            existingBytes = await database.ServerDefinitionVersionFiles
                .AsNoTracking()
                .Where(file => file.ServerDefinitionVersion.ServerDefinitionId == definitionId)
                .SumAsync(file => file.Artifact.SizeBytes, cancellationToken);

            if (await database.ServerDefinitionVersions.AsNoTracking().AnyAsync(
                    item => item.ServerDefinitionId == definitionId && item.Version == version,
                    cancellationToken))
            {
                issues.Add(new UploadIssue(
                    "version_exists",
                    $"The version '{version}' already exists for this server definition.",
                    Property: "version"));
            }
        }
        else if (newDefinition is not null)
        {
            if (!await database.Games.AsNoTracking().AnyAsync(item => item.Id == newDefinition.GameId, cancellationToken))
            {
                issues.Add(new UploadIssue(
                    "game_not_found",
                    "The game was not found.",
                    Property: "newServerDefinition.gameId"));
            }

            if (await database.ServerDefinitions.AsNoTracking().AnyAsync(
                    item => item.OwnerUserId == ownerUserId && item.Slug == newDefinition.Slug,
                    cancellationToken))
            {
                issues.Add(new UploadIssue(
                    "slug_taken",
                    "You already have a server definition with this slug.",
                    Property: "newServerDefinition.slug"));
            }
        }

        return new TargetResolution(new DefinitionTarget(serverDefinitionId, existingBytes), issues);
    }

    public async Task<IReadOnlyDictionary<string, BlobInfo>> GetArtifactsByHashAsync(
        IReadOnlyCollection<string> hashes,
        CancellationToken cancellationToken)
    {
        var hashArray = hashes.ToArray();
        var artifacts = await database.Artifacts
            .AsNoTracking()
            .Where(item => hashArray.Contains(item.Sha256))
            .ToListAsync(cancellationToken);

        return artifacts.ToDictionary(
            item => item.Sha256,
            item => new BlobInfo(item.Sha256, item.StorageKey, item.SizeBytes),
            StringComparer.Ordinal);
    }

    public async Task<bool> IsReferencedAsync(string sha256, CancellationToken cancellationToken) =>
        await database.Artifacts.AsNoTracking().AnyAsync(item => item.Sha256 == sha256, cancellationToken);

    public async Task<SavedVersion> SaveVersionAsync(
        SaveVersionCommand command,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            database.ChangeTracker.Clear();
            try
            {
                var saved = await StageEntitiesAsync(command, cancellationToken);
                await database.SaveChangesAsync(cancellationToken);
                database.ChangeTracker.Clear();
                return saved;
            }
            catch (DbUpdateException exception)
            {
                database.ChangeTracker.Clear();
                var constraint = (exception.InnerException as PostgresException)?.ConstraintName;
                if (constraint?.Contains("ServerDefinitionId_Version", StringComparison.Ordinal) == true)
                {
                    throw new VersionUploadException(
                        "version_exists",
                        $"The version '{command.Version}' already exists for this server definition.",
                        innerException: exception);
                }

                if (constraint?.Contains("OwnerUserId_Slug", StringComparison.Ordinal) == true)
                {
                    throw new VersionUploadException(
                        "slug_taken",
                        "You already have a server definition with this slug.",
                        innerException: exception);
                }

                // A concurrent upload may have created an artifact with the same
                // hash first; retrying reuses it.
                if (attempt >= MaxSaveAttempts || constraint?.Contains("Artifacts", StringComparison.Ordinal) != true)
                {
                    throw;
                }
            }
            catch
            {
                database.ChangeTracker.Clear();
                throw;
            }
        }
    }

    private async Task<SavedVersion> StageEntitiesAsync(
        SaveVersionCommand command,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        Guid definitionId;
        if (command.ServerDefinitionId is { } existingId)
        {
            var owned = await database.ServerDefinitions.AnyAsync(
                item => item.Id == existingId && item.OwnerUserId == command.OwnerUserId,
                cancellationToken);
            if (!owned)
            {
                throw new VersionUploadException("target_not_found", "The server definition was not found.");
            }

            definitionId = existingId;
        }
        else
        {
            var data = command.NewServerDefinition
                ?? throw new InvalidOperationException("A target definition is required.");
            var definition = new ServerDefinition
            {
                OwnerUserId = command.OwnerUserId,
                CreatedByUserId = command.OwnerUserId,
                GameId = data.GameId,
                Name = data.Name,
                Slug = data.Slug,
                Description = data.Description,
                PublisherType = data.PublisherType,
                Visibility = data.Visibility,
                Status = command.Publish ? ServerDefinitionStatus.Published : ServerDefinitionStatus.Draft
            };
            database.ServerDefinitions.Add(definition);
            definitionId = definition.Id;
        }

        var hashes = command.Blobs.Keys.ToArray();
        var artifacts = await database.Artifacts
            .Where(item => hashes.Contains(item.Sha256))
            .ToDictionaryAsync(item => item.Sha256, StringComparer.Ordinal, cancellationToken);
        foreach (var (sha256, blob) in command.Blobs)
        {
            if (artifacts.ContainsKey(sha256))
            {
                continue;
            }

            var artifact = new Artifact
            {
                CreatedByUserId = command.OwnerUserId,
                Sha256 = sha256,
                StorageKey = blob.StorageKey,
                SizeBytes = blob.SizeBytes
            };
            database.Artifacts.Add(artifact);
            artifacts[sha256] = artifact;
        }

        var version = new ServerDefinitionVersion
        {
            ServerDefinitionId = definitionId,
            CreatedByUserId = command.OwnerUserId,
            Version = command.Version,
            ChangeNotes = command.ChangeNotes,
            Tags = command.Tags.ToList(),
            ManifestSchemaVersion = command.ManifestSchemaVersion,
            Status = command.Publish ? ServerDefinitionVersionStatus.Published : ServerDefinitionVersionStatus.Draft,
            UserManifestJson = command.UserManifestJson,
            ResolvedManifestJson = command.ResolvedManifestJson,
            MonitoringConfigurationJson = command.MonitoringConfigurationJson,
            PublishedAt = command.Publish ? now : null
        };
        database.ServerDefinitionVersions.Add(version);

        foreach (var file in command.Files)
        {
            database.ServerDefinitionVersionFiles.Add(new ServerDefinitionVersionFile
            {
                ServerDefinitionVersionId = version.Id,
                CreatedByUserId = command.OwnerUserId,
                ArtifactId = artifacts[file.Sha256].Id,
                Path = file.Path
            });
        }

        return new SavedVersion(definitionId, version.Id);
    }
}
