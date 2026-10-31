using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services.Adapters;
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
    public const string FabricArchiveFileName = "playvia-minecraft-fabric-server.zip";
    public const string FabricSampleVersion = "0.2.0-dev-fabric";
    public const string ManagedSampleVersion = "0.2.0-dev";
    public const string PaperArchiveFileName = "playvia-minecraft-paper-server.zip";
    public const string PaperSampleVersion = "0.3.0-dev-paper";

    private static readonly Guid GameId =
        Guid.Parse("0199EF20-0000-7000-8000-000000000002");
    private static readonly Guid DefinitionId =
        Guid.Parse("0199EF20-0000-7000-8000-000000000003");
    private const string ExternalProvider = "igdb";
    private const string ExternalGameId = "121";

    // Game monitoring and the readiness port of the sample package's service.
    public const string SampleMonitoringConfiguration =
        """{"game":{"type":"minecraft-slp","service":"minecraft","port":25565}}""";

    // The main Minecraft adapter with only the features each sample runtime can
    // really support. Vanilla loads no mods, and only Paper reports loaded
    // chunks. RCON is the itzg image's default (ENABLE_RCON is not disabled; the
    // image generates the password inside the container), and the console
    // features were verified against that image. The container command line
    // and the file manager are platform capabilities and are never declared.
    public const string SampleAdapterConfiguration =
        """
        {
          "adapter": "minecraft",
          "service": "minecraft",
          "runtime": { "distribution": "vanilla", "gameVersion": "latest" },
          "features": [
            "player-count", "player-list", "tps", "mspt", "loaded-entities", "player-history",
            "graceful-shutdown", "game-commands", "managed-configuration", "world-management"
          ]
        }
        """;

    public const string FabricAdapterConfiguration =
        """
        {
          "adapter": "minecraft",
          "service": "minecraft",
          "runtime": { "distribution": "fabric", "gameVersion": "latest" },
          "features": [
            "player-count", "player-list", "tps", "mspt", "loaded-entities", "player-history",
            "graceful-shutdown", "game-commands", "managed-configuration", "mod-management", "world-management"
          ]
        }
        """;

    // The same Vanilla package with every feature its runtime (the itzg image
    // with RCON) really supports, including the administration features and
    // the MOTD (the package sets no MOTD environment variable, so the image
    // keeps server.properties' value). Not declared: mod management (Vanilla
    // loads no mods), loaded chunks (Vanilla has no command that reports them),
    // and server password and maximum players, which the Minecraft adapter
    // does not implement. They stay visible as unsupported.
    public const string ManagedAdapterConfiguration =
        """
        {
          "adapter": "minecraft",
          "service": "minecraft",
          "runtime": { "distribution": "vanilla", "gameVersion": "latest" },
          "features": [
            "player-count", "player-list", "tps", "mspt", "loaded-entities", "player-history",
            "game-commands", "player-kick", "whitelist", "server-logs", "player-messages", "operators",
            "world-management", "managed-configuration", "graceful-shutdown", "motd"
          ]
        }
        """;

    // Paper (latest, verified on Paper 26.3) adds loaded chunks through
    // /paper chunkinfo. Paper stores the Nether and the End in separate
    // folders, so world management is not declared; it loads plugins, not mods.
    public const string PaperAdapterConfiguration =
        """
        {
          "adapter": "minecraft",
          "service": "minecraft",
          "runtime": { "distribution": "paper", "gameVersion": "latest" },
          "features": [
            "player-count", "player-list", "tps", "mspt", "loaded-entities", "loaded-chunks", "player-history",
            "game-commands", "player-kick", "whitelist", "server-logs", "player-messages", "operators",
            "managed-configuration", "graceful-shutdown", "motd"
          ]
        }
        """;

    private sealed record Sample(string Version, string ArchiveFileName, string AdapterConfiguration, string ChangeNotes);

    private static readonly Sample[] Samples =
    [
        new(SampleVersion, SampleArchiveFileName, SampleAdapterConfiguration, VanillaNotes),
        new(FabricSampleVersion, FabricArchiveFileName, FabricAdapterConfiguration,
            "# Fabric sample\n\nThe latest Minecraft release with the Fabric loader. Mods can be uploaded, staged and activated."),
        new(ManagedSampleVersion, SampleArchiveFileName, ManagedAdapterConfiguration,
            "# Managed Vanilla sample\n\nThe Vanilla package with the administration features its runtime supports: " +
            "kicking players, messages, whitelist, operators, the server log, the real-time game console and the " +
            "MOTD (applied with a restart). Mods, loaded chunks, a server password and the maximum player count are " +
            "not supported by this runtime or adapter and are shown as such."),
        new(PaperSampleVersion, PaperArchiveFileName, PaperAdapterConfiguration,
            "# Paper sample\n\nThe latest Paper server. Besides the administration features it reports loaded chunks " +
            "(/paper chunkinfo) and loaded entities through RCON. Mods and world switching are not supported by Paper.")
    ];

    private const string VanillaNotes = @"# Favet rapi nam Pergama

                    ## Dextera sequuntur aethere materna

                    ### Dracone parum tamen refelli

                    Lorem markdownum Glaucus poenas iussis astris indoluit funeribus munus? Sive
                    cognoscenti time concutit ei coniuge facibus prior, et sumat. Deum opus, non
                    mentita, posset nec morabar fixit. *Secessit Calliope*, Luna dissipat tremat
                    pater retro **caudas** obest quam. Sic an fugias vate pro: ero subsedit regna
                    ponti Pelops, saevis mente.";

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

    // Removes the sample definition and everything created from it, then
    // recreates it through the pipeline from the incoming sample packages:
    //  - servers of its versions: their runtime (containers, volumes, game
    //    data), workspace and staged uploads, then their operations, backups,
    //    metric samples and the instances themselves;
    //  - drafts of its versions and its version upload operations;
    //  - its versions, feature verifications and file mappings;
    //  - artifacts no other version references, and every unreferenced blob.
    // Runtime resources go first: if one cannot be removed, no row is deleted
    // and the reset can be repeated. The blob cleanup is store-wide, so do not
    // run a reset while the API is processing an upload.
    public static async Task ResetAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var database = services.GetRequiredService<PlayViaDbContext>();
        var versionIds = await database.ServerDefinitionVersions
            .Where(item => item.ServerDefinitionId == DefinitionId)
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);
        var servers = await database.ServerInstances
            .Where(item => versionIds.Contains(item.ServerDefinitionVersionId))
            .ToListAsync(cancellationToken);
        var serverIds = servers.Select(item => item.Id).ToList();
        var operations = await database.ServerOperations
            .Where(item => serverIds.Contains(item.ServerInstanceId))
            .ToListAsync(cancellationToken);

        await RemoveServerResourcesAsync(services, database, servers, operations, cancellationToken);

        database.ServerBackups.RemoveRange(
            await database.ServerBackups
                .Where(item => serverIds.Contains(item.ServerInstanceId))
                .ToListAsync(cancellationToken));
        database.ServerOperations.RemoveRange(operations);
        // Metric samples are removed by their cascading foreign key.
        database.ServerInstances.RemoveRange(servers);
        database.ServerDrafts.RemoveRange(
            await database.ServerDrafts
                .Where(item => versionIds.Contains(item.ServerDefinitionVersionId))
                .ToListAsync(cancellationToken));
        database.VersionUploadOperations.RemoveRange(
            await database.VersionUploadOperations
                .Where(item => item.ServerDefinitionId == DefinitionId ||
                               (item.ServerDefinitionVersionId != null &&
                                versionIds.Contains(item.ServerDefinitionVersionId.Value)))
                .ToListAsync(cancellationToken));
        database.ServerDefinitionVersionFeatures.RemoveRange(
            await database.ServerDefinitionVersionFeatures
                .Where(item => versionIds.Contains(item.ServerDefinitionVersionId))
                .ToListAsync(cancellationToken));
        var files = await database.ServerDefinitionVersionFiles
            .Where(item => versionIds.Contains(item.ServerDefinitionVersionId))
            .ToListAsync(cancellationToken);
        var artifactIds = files.Select(item => item.ArtifactId).Distinct().ToList();
        database.ServerDefinitionVersionFiles.RemoveRange(files);
        // Artifacts are shared by content; keep those another version still maps.
        database.Artifacts.RemoveRange(
            await database.Artifacts
                .Where(item => artifactIds.Contains(item.Id) &&
                               !item.VersionFiles.Any(file => !versionIds.Contains(file.ServerDefinitionVersionId)))
                .ToListAsync(cancellationToken));
        database.ServerDefinitionVersions.RemoveRange(
            await database.ServerDefinitionVersions
                .Where(item => versionIds.Contains(item.Id))
                .ToListAsync(cancellationToken));
        database.ServerDefinitions.RemoveRange(
            await database.ServerDefinitions
                .Where(item => item.Id == DefinitionId)
                .ToListAsync(cancellationToken));
        await database.SaveChangesAsync(cancellationToken);
        database.ChangeTracker.Clear();

        await services.GetRequiredService<IArtifactBlobStore>().CleanupAbandonedAsync(
            TimeSpan.Zero,
            services.GetRequiredService<IVersionUploadRepository>(),
            cancellationToken);

        await EnsureExistsAsync(services, cancellationToken);
    }

    private static async Task RemoveServerResourcesAsync(
        IServiceProvider services,
        PlayViaDbContext database,
        IReadOnlyList<ServerInstance> servers,
        IReadOnlyList<ServerOperation> operations,
        CancellationToken cancellationToken)
    {
        if (servers.Count == 0)
        {
            return;
        }

        var strategies = services.GetRequiredService<IDeploymentStrategyResolver>();
        var hostingModes = await database.DeploymentTargets
            .Where(item => servers.Select(server => server.DeploymentTargetId).Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.HostingMode, cancellationToken);

        // Deleted servers had their resources removed before they were marked deleted.
        foreach (var server in servers.Where(item => item.DeletedAt is null))
        {
            var reference = new ServerRuntimeReference(
                server.Id,
                hostingModes[server.DeploymentTargetId],
                server.RuntimeId,
                new ServerReadiness(null, null));
            try
            {
                await strategies.Resolve(reference.HostingMode).DeleteAsync(reference, cancellationToken);
            }
            catch (DeploymentException exception) when (
                exception.Kind == DeploymentFailureKind.Unsupported && server.RuntimeId is null)
            {
                // Nothing was ever provisioned for an unsupported hosting mode.
            }
        }

        // Content uploads still waiting for their operation.
        var uploads = services.GetRequiredService<IServerUploadStore>();
        foreach (var uploadId in operations
                     .Select(item => ServerOperationPayload.Parse(item.PayloadJson).UploadId)
                     .OfType<Guid>())
        {
            await uploads.DeleteAsync(uploadId, cancellationToken);
        }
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

        foreach (var sample in Samples)
        {
            await EnsureVersionAsync(services, database, definition.Id, sample, cancellationToken);
        }
    }

    private static async Task EnsureVersionAsync(
        IServiceProvider services,
        PlayViaDbContext database,
        Guid definitionId,
        Sample sample,
        CancellationToken cancellationToken)
    {
        var existing = await database.ServerDefinitionVersions
            .Where(item => item.ServerDefinitionId == definitionId && item.Version == sample.Version)
            .Select(item => new
            {
                item.Id,
                HasFiles = item.Files.Any(),
                item.MonitoringConfigurationJson
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (existing is { HasFiles: true })
        {
            var version = await database.ServerDefinitionVersions.SingleAsync(
                item => item.Id == existing.Id, cancellationToken);
            if (existing.MonitoringConfigurationJson is null)
            {
                // Development data seeded before monitoring existed.
                version.MonitoringConfigurationJson = SampleMonitoringConfiguration;
                await database.SaveChangesAsync(cancellationToken);
            }

            // Development data seeded before the adapter registry existed, or
            // verified by an older adapter (for example before it recorded
            // which server.properties entries the package leaves to the
            // server), is verified again with the same validator as an
            // upload, never assumed.
            await VerifyExistingVersionAsync(services, database, version, sample, cancellationToken);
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

        await UploadSampleVersionAsync(services, definitionId, sample, cancellationToken);
    }

    private static async Task VerifyExistingVersionAsync(
        IServiceProvider services,
        PlayViaDbContext database,
        ServerDefinitionVersion version,
        Sample sample,
        CancellationToken cancellationToken)
    {
        var compose = await database.ServerDefinitionVersionFiles
            .Where(file => file.ServerDefinitionVersionId == version.Id && file.Path == PackageConventions.ComposeFileName)
            .Select(file => file.Artifact.StorageKey)
            .SingleAsync(cancellationToken);
        string composeSource;
        await using (var stream = await services.GetRequiredService<IArtifactBlobStore>().OpenReadAsync(compose, cancellationToken))
        using (var reader = new StreamReader(stream))
        {
            composeSource = await reader.ReadToEndAsync(cancellationToken);
        }

        var monitoring = services.GetRequiredService<IGameMonitorRegistry>().Parse(version.MonitoringConfigurationJson);
        var (verified, issues) = await services.GetRequiredService<AdapterConfigurationValidator>().ValidateAsync(
            sample.AdapterConfiguration,
            $"{ExternalProvider}:{ExternalGameId}",
            composeSource,
            monitoring.Configuration,
            cancellationToken);
        if (verified is null)
        {
            throw new InvalidOperationException(
                $"The development sample version '{sample.Version}' failed feature verification: " +
                string.Join(" ", issues.Select(issue => issue.Message)));
        }

        if (version.AdapterConfigurationJson is { } current &&
            JsonNode.DeepEquals(JsonNode.Parse(current), JsonNode.Parse(verified.NormalizedConfigurationJson)))
        {
            return;
        }

        database.ServerDefinitionVersionFeatures.RemoveRange(
            await database.ServerDefinitionVersionFeatures
                .Where(feature => feature.ServerDefinitionVersionId == version.Id)
                .ToListAsync(cancellationToken));
        version.GameAdapterId = verified.AdapterId;
        version.AdapterConfigurationJson = verified.NormalizedConfigurationJson;
        version.FeaturesVerifiedAt = DateTimeOffset.UtcNow;
        foreach (var feature in verified.Features)
        {
            database.ServerDefinitionVersionFeatures.Add(new ServerDefinitionVersionFeature
            {
                ServerDefinitionVersionId = version.Id,
                AdapterFeatureId = feature.FeatureId,
                Verification = feature.Verification,
                Reason = feature.Reason
            });
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    private static async Task UploadSampleVersionAsync(
        IServiceProvider services,
        Guid definitionId,
        Sample sample,
        CancellationToken cancellationToken)
    {
        var pipeline = services.GetRequiredService<IVersionUploadPipeline>();
        var archivePath = LocateSampleArchive(
            services.GetRequiredService<IOptions<LocalStorageOptions>>().Value,
            sample.ArchiveFileName);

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
                Version = sample.Version,
                ChangeNotes = sample.ChangeNotes,
                PublishOnSuccess = true,
                UserManifestJson = SampleManifest,
                MonitoringConfigurationJson = SampleMonitoringConfiguration,
                AdapterConfigurationJson = sample.AdapterConfiguration,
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

    private static string LocateSampleArchive(LocalStorageOptions options, string fileName)
    {
        var searched = new List<string>();

        if (!string.IsNullOrWhiteSpace(options.UploadSourceDirectory) &&
            Directory.Exists(options.UploadSourceDirectory))
        {
            var configured = Path.Combine(options.UploadSourceDirectory, fileName);
            if (File.Exists(configured))
            {
                return configured;
            }

            searched.Add(configured);
        }

        var bundled = Path.Combine(AppContext.BaseDirectory, "Assets", fileName);
        if (File.Exists(bundled))
        {
            return bundled;
        }

        searched.Add(bundled);
        throw new InvalidOperationException(
            $"The development sample package '{fileName}' was not found. Looked in: " +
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
