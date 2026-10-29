using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Services;
using PlayVia.Application.Exceptions;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Games;
using PlayVia.Infrastructure.Persistence;
using PlayVia.Infrastructure.Services;

namespace PlayVia.Tests;

public sealed class DevelopmentSampleDataSeederTests
{
    private static async Task AddPlatformUserAsync(PlayViaDbContext database)
    {
        database.Users.Add(new ApplicationUser
        {
            Id = PlatformUserProvisioner.UserId,
            UserName = "platform",
            DisplayName = "PlayVia",
            NormalizedDisplayName = "PLAYVIA"
        });
        await database.SaveChangesAsync();
    }

    [Fact]
    public async Task SeedsSampleVersionThroughThePipelineAndIsIdempotent()
    {
        await using var host = UploadPipelineHost.Create();
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        await AddPlatformUserAsync(database);

        await DevelopmentSampleDataSeeder.EnsureExistsAsync(scope.ServiceProvider);
        var blobsAfterFirstRun = host.PublishedBlobs().Count;
        await DevelopmentSampleDataSeeder.EnsureExistsAsync(scope.ServiceProvider);

        // Each sample went through the real smoke-test stage exactly once.
        Assert.Equal(["start", "wait", "remove", "start", "wait", "remove", "start", "wait", "remove"], host.Runtime.Calls);
        Assert.Equal(blobsAfterFirstRun, host.PublishedBlobs().Count);

        var game = await database.Games.SingleAsync(
            item => item.ExternalProvider == "igdb" && item.ExternalGameId == "121");
        Assert.True(game.IsActive);

        var definition = await database.ServerDefinitions
            .Include(item => item.Versions)
            .SingleAsync(item => item.GameId == game.Id);
        Assert.Equal(PlayVia.Infrastructure.Services.PlatformUserProvisioner.UserId, definition.OwnerUserId);
        Assert.Equal(ServerDefinitionVisibility.Public, definition.Visibility);
        Assert.Equal(ServerDefinitionStatus.Published, definition.Status);

        Assert.Equal(
            [DevelopmentSampleDataSeeder.SampleVersion, DevelopmentSampleDataSeeder.FabricSampleVersion,
             DevelopmentSampleDataSeeder.ManagedSampleVersion],
            definition.Versions.Select(item => item.Version).Order());
        var version = definition.Versions.Single(item => item.Version == DevelopmentSampleDataSeeder.SampleVersion);
        Assert.Equal(ServerDefinitionVersionStatus.Published, version.Status);
        Assert.NotNull(version.PublishedAt);
        Assert.Contains("\"id\":\"max-players\"", version.ResolvedManifestJson);
        var manifest = UserManifestParser.ParseManifest(version.UserManifestJson, 200).Manifest!;
        var serverNameField = manifest.Fields.Single(field => field.Id == "server-name");
        Assert.Equal("^[A-Za-z0-9][A-Za-z0-9 _-]{2,31}$", serverNameField.Regex);
        Assert.NotNull(serverNameField.RegexErrorMessage);
        Assert.True(serverNameField.Required);
        var playerCountField = manifest.Fields.Single(field => field.Id == "max-players");
        Assert.True(playerCountField.Required);
        var optionalDescription = manifest.Fields.Single(field => field.Id == "server-description");
        Assert.False(optionalDescription.Required);
        Assert.Equal("", optionalDescription.Default.GetString());
        Assert.Equal("At least one player is required.", playerCountField.MinErrorMessage);
        Assert.Equal("The server supports up to 100 players.", playerCountField.MaxErrorMessage);
        Assert.Contains(manifest.Fields, field => field.Type == "multi-select");
        Assert.Contains(manifest.Fields, field => field.Type == "autocomplete");
        Assert.Contains(manifest.Fields, field => field.Type == "multi-autocomplete");

        var files = await database.ServerDefinitionVersionFiles
            .Where(item => item.ServerDefinitionVersionId == version.Id)
            .Include(item => item.Artifact)
            .ToListAsync();
        var file = Assert.Single(files);
        Assert.Equal("docker-compose.yml", file.Path);
        // The managed sample reuses the Vanilla package, so its content is stored once.
        Assert.Equal(2, host.PublishedBlobs().Count);
        Assert.Equal(2, await database.Artifacts.CountAsync());

        var catalog = await new GameCatalogRepository(database)
            .GetActiveGameDetailsByIdAsync(game.Id, CancellationToken.None);
        Assert.NotNull(catalog);
        Assert.Equal(definition.Id, Assert.Single(catalog.ServerDefinitions).Id);
    }

    [Fact]
    public async Task SampleVersionsDeclareOnlyFeaturesTheirRuntimeSupportsAndPassVerification()
    {
        await using var host = UploadPipelineHost.Create();
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        await AddPlatformUserAsync(database);

        await DevelopmentSampleDataSeeder.EnsureExistsAsync(scope.ServiceProvider);

        var versions = await database.ServerDefinitionVersions
            .Include(item => item.GameAdapter)
            .Include(item => item.Features).ThenInclude(item => item.AdapterFeature)
            .ToListAsync();
        Assert.All(versions, item =>
        {
            Assert.Equal("minecraft", item.GameAdapter!.Key);
            Assert.NotNull(item.FeaturesVerifiedAt);
            Assert.All(item.Features, feature => Assert.Equal(FeatureVerification.Verified, feature.Verification));
            // Features without a real implementation or data source are never declared.
            Assert.DoesNotContain(item.Features, feature => feature.AdapterFeature.Key is
                "loaded-chunks" or "server-password" or "motd" or "max-players");
        });

        // The managed sample declares every administration feature its runtime supports.
        var managed = versions.Single(item => item.Version == DevelopmentSampleDataSeeder.ManagedSampleVersion);
        Assert.Superset(
            new HashSet<string> { "game-commands", "player-kick", "whitelist", "server-logs", "player-messages", "operators" },
            managed.Features.Select(feature => feature.AdapterFeature.Key).ToHashSet());
        Assert.DoesNotContain(managed.Features, feature => feature.AdapterFeature.Key == "mod-management");

        var vanilla = versions.Single(item => item.Version == DevelopmentSampleDataSeeder.SampleVersion);
        var fabric = versions.Single(item => item.Version == DevelopmentSampleDataSeeder.FabricSampleVersion);
        Assert.DoesNotContain(vanilla.Features, feature => feature.AdapterFeature.Key == "mod-management");
        Assert.Contains(fabric.Features, feature => feature.AdapterFeature.Key == "mod-management");
        Assert.Contains("\"distribution\":\"fabric\"", fabric.AdapterConfigurationJson);
        Assert.Contains("\"gameVersion\":\"1.21.1\"", fabric.AdapterConfigurationJson);
    }

    [Fact]
    public async Task VerifiesALegacySampleVersionWithoutUploadingItAgain()
    {
        await using var host = UploadPipelineHost.Create();
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        await AddPlatformUserAsync(database);
        await DevelopmentSampleDataSeeder.EnsureExistsAsync(scope.ServiceProvider);

        // A version seeded before the adapter registry existed.
        var legacy = await database.ServerDefinitionVersions
            .Include(item => item.Features)
            .SingleAsync(item => item.Version == DevelopmentSampleDataSeeder.SampleVersion);
        database.ServerDefinitionVersionFeatures.RemoveRange(legacy.Features);
        legacy.GameAdapterId = null;
        legacy.AdapterConfigurationJson = null;
        legacy.FeaturesVerifiedAt = null;
        await database.SaveChangesAsync();
        host.Runtime.Calls.Clear();

        await DevelopmentSampleDataSeeder.EnsureExistsAsync(scope.ServiceProvider);

        Assert.Empty(host.Runtime.Calls);
        database.ChangeTracker.Clear();
        var verified = await database.ServerDefinitionVersions
            .Include(item => item.Features)
            .SingleAsync(item => item.Id == legacy.Id);
        Assert.NotNull(verified.AdapterConfigurationJson);
        Assert.Equal(10, verified.Features.Count);
    }

    [Fact]
    public async Task DoesNotClaimSuccessWhenThePipelineFails()
    {
        await using var host = UploadPipelineHost.Create();
        host.Runtime.ReadinessFailure = new ContainerRuntimeException(
            ContainerFailureKind.NotReady,
            "The service did not become ready.");
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DevelopmentSampleDataSeeder.EnsureExistsAsync(scope.ServiceProvider));

        Assert.Contains("smoke_test_not_ready", exception.Message);
        Assert.Empty(await database.ServerDefinitionVersions.ToListAsync());
        Assert.Empty(await database.ServerDefinitionVersionFiles.ToListAsync());
        Assert.Empty(host.PublishedBlobs());
    }

    [Fact]
    public async Task ResetRecreatesTheSampleVersion()
    {
        await using var host = UploadPipelineHost.Create();
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        await AddPlatformUserAsync(database);
        await DevelopmentSampleDataSeeder.EnsureExistsAsync(scope.ServiceProvider);

        await DevelopmentSampleDataSeeder.ResetAsync(scope.ServiceProvider);

        Assert.Equal(3, await database.ServerDefinitionVersions.CountAsync());
        Assert.Equal(3, await database.ServerDefinitionVersionFiles.CountAsync());
        Assert.Equal(18, host.Runtime.Calls.Count);
    }

    [Fact]
    public async Task ReplacesALegacySampleVersionThatHasNoFiles()
    {
        await using var host = UploadPipelineHost.Create();
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        await AddPlatformUserAsync(database);
        await DevelopmentSampleDataSeeder.EnsureExistsAsync(scope.ServiceProvider);
        var version = await database.ServerDefinitionVersions.SingleAsync(
            item => item.Version == DevelopmentSampleDataSeeder.SampleVersion);
        database.ServerDefinitionVersionFiles.RemoveRange(
            database.ServerDefinitionVersionFiles.Where(item => item.ServerDefinitionVersionId == version.Id));
        await database.SaveChangesAsync();
        var legacyId = version.Id;

        await DevelopmentSampleDataSeeder.EnsureExistsAsync(scope.ServiceProvider);

        var current = await database.ServerDefinitionVersions.SingleAsync(
            item => item.Version == DevelopmentSampleDataSeeder.SampleVersion);
        Assert.NotEqual(legacyId, current.Id);
        Assert.Equal(3, await database.ServerDefinitionVersionFiles.CountAsync());
    }
}
