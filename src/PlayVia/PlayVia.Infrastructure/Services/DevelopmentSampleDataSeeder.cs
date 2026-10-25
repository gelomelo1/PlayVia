using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;
using PlayVia.Infrastructure.Storage;

namespace PlayVia.Infrastructure.Services;

// Development-only sample data. The sample version is created through the same
// upload pipeline as any real upload (validation, rendering, container smoke
// test, hashing, content-addressed storage and the transactional save); there
// is no shortcut for seeded versions. Callers must only invoke it in Development.
public static class DevelopmentSampleDataSeeder
{
    public const string SampleArchiveFileName = "playvia-minecraft-server.zip";
    public const string SampleVersion = "0.1.0-dev";

    private static readonly Guid GameId =
        Guid.Parse("0199EF20-0000-7000-8000-000000000002");
    private static readonly Guid DefinitionId =
        Guid.Parse("0199EF20-0000-7000-8000-000000000003");
    private const string ExternalProvider = "igdb";
    private const string ExternalGameId = "121";

    // Game monitoring and the readiness port of the sample package's service.
    public const string SampleMonitoringConfiguration =
        """{"game":{"type":"minecraft-slp","service":"minecraft","port":25565}}""";

    private const string SampleManifest =
        """
        {
          "schemaVersion": 1,
          "fields": [
            {
              "id": "server-name",
              "label": "Server name",
              "type": "text",
              "default": "My Sample Server",
              "section": "Basic Settings",
              "placeholder": "Enter a server name",
              "regex": "^[A-Za-z0-9][A-Za-z0-9 _-]{2,31}$",
              "regexErrorMessage": "Use 3–32 letters, numbers, spaces, hyphens or underscores."
            },
            {
              "id": "max-players",
              "label": "Maximum players",
              "type": "number",
              "default": 20,
              "section": "Gameplay",
              "min": 1,
              "max": 100,
              "step": 1,
              "minErrorMessage": "At least one player is required.",
              "maxErrorMessage": "The server supports up to 100 players.",
              "hint": "Maximum simultaneous players"
            },
            {
              "id": "game-modes",
              "label": "Game modes",
              "type": "multi-select",
              "default": ["survival"],
              "section": "Gameplay",
              "options": [
                { "label": "Survival", "value": "survival" },
                { "label": "Creative", "value": "creative" },
                { "label": "Adventure", "value": "adventure" }
              ]
            },
            {
              "id": "difficulty",
              "label": "Difficulty",
              "type": "autocomplete",
              "default": "normal",
              "section": "Gameplay",
              "options": [
                { "label": "Peaceful", "value": "peaceful" },
                { "label": "Easy", "value": "easy" },
                { "label": "Normal", "value": "normal" },
                { "label": "Hard", "value": "hard" }
              ]
            },
            {
              "id": "server-description",
              "label": "Server description",
              "type": "textarea",
              "default": "",
              "required": false,
              "section": "Basic Settings",
              "placeholder": "Add an optional description"
            },
            {
              "id": "server-tags",
              "label": "Server tags",
              "type": "multi-autocomplete",
              "default": ["community"],
              "section": "Basic Settings",
              "options": [
                { "label": "Community", "value": "community" },
                { "label": "PvE", "value": "pve" },
                { "label": "PvP", "value": "pvp" }
              ]
            }
          ]
        }
        """;

    // Removes the sample definition's versions (and their file mappings) so they
    // can be recreated through the pipeline. Shared artifact content is kept: it
    // is global, and unreferenced blobs are reclaimed by the storage cleanup.
    // Fails on FK restrict if something (e.g. a server instance) still references them.
    public static async Task ResetAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var database = services.GetRequiredService<PlayViaDbContext>();
        database.ServerDefinitionVersionFiles.RemoveRange(
            await database.ServerDefinitionVersionFiles
                .Where(item => item.ServerDefinitionVersion.ServerDefinitionId == DefinitionId)
                .ToListAsync(cancellationToken));
        database.ServerDefinitionVersions.RemoveRange(
            await database.ServerDefinitionVersions
                .Where(item => item.ServerDefinitionId == DefinitionId)
                .ToListAsync(cancellationToken));
        database.ServerDefinitions.RemoveRange(
            await database.ServerDefinitions
                .Where(item => item.Id == DefinitionId)
                .ToListAsync(cancellationToken));
        await database.SaveChangesAsync(cancellationToken);

        await EnsureExistsAsync(services, cancellationToken);
    }

    public static async Task EnsureExistsAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var database = services.GetRequiredService<PlayViaDbContext>();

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
                Description = "Development sample server",
                PublisherType = PublisherType.Platform,
                Visibility = ServerDefinitionVisibility.Public,
                Status = ServerDefinitionStatus.Published
            };
            database.ServerDefinitions.Add(definition);
            await database.SaveChangesAsync(cancellationToken);
        }

        var existing = await database.ServerDefinitionVersions
            .Where(item => item.ServerDefinitionId == DefinitionId && item.Version == SampleVersion)
            .Select(item => new { item.Id, HasFiles = item.Files.Any(), item.MonitoringConfigurationJson })
            .SingleOrDefaultAsync(cancellationToken);
        if (existing is { HasFiles: true })
        {
            if (existing.MonitoringConfigurationJson is null)
            {
                // Development data seeded before monitoring existed.
                var version = await database.ServerDefinitionVersions.SingleAsync(
                    item => item.Id == existing.Id, cancellationToken);
                version.MonitoringConfigurationJson = SampleMonitoringConfiguration;
                await database.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        if (existing is not null)
        {
            // A version from before file mappings existed has no content; replace it.
            database.ServerDefinitionVersions.RemoveRange(
                await database.ServerDefinitionVersions
                    .Where(item => item.Id == existing.Id)
                    .ToListAsync(cancellationToken));
            await database.SaveChangesAsync(cancellationToken);
        }

        await UploadSampleVersionAsync(services, definition.Id, cancellationToken);
    }

    private static async Task UploadSampleVersionAsync(
        IServiceProvider services,
        Guid definitionId,
        CancellationToken cancellationToken)
    {
        var pipeline = services.GetRequiredService<IVersionUploadPipeline>();
        var archivePath = LocateSampleArchive(
            services.GetRequiredService<IOptions<LocalStorageOptions>>().Value);

        // The seeder opens the archive and owns the stream; the pipeline only reads it.
        await using var archive = new FileStream(
            archivePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            FileOptions.Asynchronous | FileOptions.RandomAccess);

        var result = await pipeline.UploadAsync(
            new VersionUploadRequest
            {
                OwnerUserId = PlatformUserProvisioner.UserId,
                ServerDefinitionId = definitionId,
                Version = SampleVersion,
                ChangeNotes = @"# Favet rapi nam Pergama

                    ## Dextera sequuntur aethere materna

                    ### Dracone parum tamen refelli

                    Lorem markdownum Glaucus poenas iussis astris indoluit funeribus munus? Sive
                    cognoscenti time concutit ei coniuge facibus prior, et sumat. Deum opus, non
                    mentita, posset nec morabar fixit. *Secessit Calliope*, Luna dissipat tremat
                    pater retro **caudas** obest quam. Sic an fugias vate pro: ero subsedit regna
                    ponti Pelops, saevis mente.",
                PublishOnSuccess = true,
                UserManifestJson = SampleManifest,
                MonitoringConfigurationJson = SampleMonitoringConfiguration,
                Archive = archive,
                SmokeTest = new SmokeTestConfiguration(
                    new Dictionary<string, JsonElement>
                    {
                        ["server-name"] = JsonSerializer.SerializeToElement("PlayVia smoke test"),
                        ["max-players"] = JsonSerializer.SerializeToElement(5)
                    },
                    // The itzg/minecraft-server image declares its own health check.
                    new ReadinessProbe(
                        ReadinessProbeKind.ComposeHealthCheck,
                        "minecraft",
                        Timeout: TimeSpan.FromMinutes(10)))
            },
            cancellationToken);

        if (!result.Succeeded)
        {
            throw new InvalidOperationException(DescribeFailure(result));
        }
    }

    private static string LocateSampleArchive(LocalStorageOptions options)
    {
        var searched = new List<string>();

        if (!string.IsNullOrWhiteSpace(options.UploadSourceDirectory) &&
            Directory.Exists(options.UploadSourceDirectory))
        {
            var configured = Path.Combine(options.UploadSourceDirectory, SampleArchiveFileName);
            if (File.Exists(configured))
            {
                return configured;
            }

            searched.Add(configured);
        }

        var bundled = Path.Combine(AppContext.BaseDirectory, "Assets", SampleArchiveFileName);
        if (File.Exists(bundled))
        {
            return bundled;
        }

        searched.Add(bundled);
        throw new InvalidOperationException(
            $"The development sample package '{SampleArchiveFileName}' was not found. Looked in: " +
            string.Join(", ", searched) +
            ". Place the ZIP in the directory configured as Storage__UploadSourceDirectory, or build the API " +
            "so the repository fixture (PlayVia.Infrastructure/Assets) is copied to the output directory.");
    }

    private static string DescribeFailure(VersionUploadResult result)
    {
        var builder = new StringBuilder()
            .Append("Development sample seeding failed at stage '")
            .Append(VersionUploadStages.Code(result.Stage))
            .Append("' (")
            .Append(result.ErrorCode)
            .Append("): ")
            .Append(result.ErrorMessage);

        foreach (var issue in result.Issues.Take(10))
        {
            builder.AppendLine().Append(" - [").Append(issue.Code).Append("] ").Append(issue.Message);
        }

        return builder.ToString();
    }
}
