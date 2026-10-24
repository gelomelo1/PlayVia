using Microsoft.EntityFrameworkCore;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;
using PlayVia.Infrastructure.Games;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Tests;

public sealed class ServerDefinitionRepositoryTests
{
    [Fact]
    public async Task CreateServerQueriesReturnOnlyRelatedSelectableVersions()
    {
        var options = new DbContextOptionsBuilder<PlayViaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var database = new PlayViaDbContext(options);
        var game = new Game { ExternalGameId = "123" };
        var owner = new ApplicationUser
        {
            DisplayName = "Definition Owner",
            NormalizedDisplayName = "DEFINITION OWNER"
        };
        var definition = new ServerDefinition
        {
            Game = game,
            OwnerUser = owner,
            Name = "Public definition",
            Status = ServerDefinitionStatus.Published,
            Visibility = ServerDefinitionVisibility.Public
        };
        var selectableVersion = CreateVersion(
            definition,
            "1.0.0",
            DateTimeOffset.UtcNow,
            "Release notes");
        selectableVersion.UserManifestJson = """{"fields":[]}""";
        var draftVersion = CreateVersion(
            definition,
            "2.0.0",
            DateTimeOffset.UtcNow.AddDays(1),
            "Draft");
        draftVersion.Status = ServerDefinitionVersionStatus.Draft;
        database.Games.Add(game);
        database.Users.Add(owner);
        database.ServerDefinitions.Add(definition);
        database.ServerDefinitionVersions.AddRange(
            selectableVersion,
            draftVersion);
        await database.SaveChangesAsync();
        var repository = new ServerDefinitionRepository(database);

        var definitionData = await repository.GetCreateServerDataByDefinitionAsync(
            game.Id,
            definition.Id,
            CancellationToken.None);
        var versionData = await repository.GetCreateServerDataByVersionAsync(
            game.Id,
            definition.Id,
            selectableVersion.Id,
            CancellationToken.None);

        Assert.NotNull(definitionData);
        Assert.NotNull(versionData);
        var returnedDefinition = Assert.Single(definitionData.ServerDefinitions);
        Assert.Equal(
            [selectableVersion.Id],
            returnedDefinition.Versions.Select(version => version.Id));
        Assert.Equal(
            """{"fields":[]}""",
            Assert.Single(Assert.Single(versionData.ServerDefinitions).Versions)
                .UserManifestJson);
        Assert.Null(await repository.GetCreateServerDataByDefinitionAsync(
            Guid.NewGuid(),
            definition.Id,
            CancellationToken.None));
        Assert.Null(await repository.GetCreateServerDataByVersionAsync(
            game.Id,
            definition.Id,
            draftVersion.Id,
            CancellationToken.None));
    }

    [Fact]
    public async Task ReturnsOnlyPublishedDeployableVersionsInNewestFirstOrder()
    {
        var options = new DbContextOptionsBuilder<PlayViaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var database = new PlayViaDbContext(options);
        var game = new Game { ExternalGameId = "123" };
        var owner = new ApplicationUser
        {
            DisplayName = "Definition Owner",
            NormalizedDisplayName = "DEFINITION OWNER"
        };
        var definition = new ServerDefinition
        {
            Game = game,
            OwnerUser = owner,
            Name = "Public definition",
            Description = "Full definition description.",
            PublisherType = PublisherType.Community,
            Status = ServerDefinitionStatus.Published,
            Visibility = ServerDefinitionVisibility.Public
        };
        var newestVersion = CreateVersion(
            definition,
            "2.0.0",
            new DateTimeOffset(2026, 10, 2, 0, 0, 0, TimeSpan.Zero),
            "## New release\n\nMarkdown **description**.",
            "1.21.4",
            "Fabric");
        var olderVersion = CreateVersion(
            definition,
            "1.0.0",
            new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero),
            "Older release.",
            "1.20.1");
        var draftVersion = CreateVersion(
            definition,
            "3.0.0",
            new DateTimeOffset(2026, 10, 3, 0, 0, 0, TimeSpan.Zero),
            "Not published.",
            "1.22.0");
        draftVersion.Status = ServerDefinitionVersionStatus.Draft;
        database.Games.Add(game);
        database.Users.Add(owner);
        database.ServerDefinitions.Add(definition);
        database.ServerDefinitionVersions.AddRange(
            newestVersion,
            olderVersion,
            draftVersion);
        await database.SaveChangesAsync();

        var repository = new ServerDefinitionRepository(database);

        var details = await repository.GetPublicDetailsAsync(
            game.Id,
            definition.Id,
            CancellationToken.None);

        Assert.NotNull(details);
        Assert.Equal("Public definition", details.Name);
        Assert.Equal("Full definition description.", details.Description);
        Assert.Equal("Definition Owner", details.Publisher);
        Assert.Equal(
            ["2.0.0", "1.0.0"],
            details.Versions.Select(version => version.Version));
        Assert.Equal(
            "## New release\n\nMarkdown **description**.",
            details.Versions[0].Description);
        Assert.Equal(["1.21.4", "Fabric"], details.Versions[0].Tags);
        Assert.Null(await repository.GetPublicDetailsAsync(
            Guid.NewGuid(),
            definition.Id,
            CancellationToken.None));
    }

    [Theory]
    [InlineData(ServerDefinitionStatus.Draft, ServerDefinitionVisibility.Public, true)]
    [InlineData(ServerDefinitionStatus.Published, ServerDefinitionVisibility.Private, true)]
    [InlineData(ServerDefinitionStatus.Published, ServerDefinitionVisibility.Unlisted, true)]
    [InlineData(ServerDefinitionStatus.Published, ServerDefinitionVisibility.Public, false)]
    public async Task DoesNotReturnDefinitionsOutsideThePublicCatalog(
        ServerDefinitionStatus status,
        ServerDefinitionVisibility visibility,
        bool isActive)
    {
        var options = new DbContextOptionsBuilder<PlayViaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var database = new PlayViaDbContext(options);
        var game = new Game { ExternalGameId = "123", IsActive = isActive };
        var owner = new ApplicationUser
        {
            DisplayName = "Owner",
            NormalizedDisplayName = "OWNER"
        };
        var definition = new ServerDefinition
        {
            Game = game,
            OwnerUser = owner,
            Status = status,
            Visibility = visibility
        };
        database.Games.Add(game);
        database.Users.Add(owner);
        database.ServerDefinitions.Add(definition);
        database.ServerDefinitionVersions.Add(CreateVersion(
            definition,
            "1.0.0",
            DateTimeOffset.UtcNow,
            "Description."));
        await database.SaveChangesAsync();

        var result = await new ServerDefinitionRepository(database)
            .GetPublicDetailsAsync(
                game.Id,
                definition.Id,
                CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task DetailsServiceMapsMetadataMarkdownAndSupportedVersionTags()
    {
        var definitionId = Guid.NewGuid();
        var gameId = Guid.NewGuid();
        var repository = new FakeServerDefinitionRepository(
            new ServerDefinitionDetailsEntry(
                definitionId,
                gameId,
                "igdb",
                "123",
                "Example definition",
                "Full description",
                "PlayVia",
                PublisherType.Platform,
                ServerDefinitionStatus.Published,
                ServerDefinitionVisibility.Public,
                [
                    new ServerDefinitionVersionDetailsEntry(
                        Guid.NewGuid(),
                        "2.0.0",
                        "## Changes\n\n**Markdown** description",
                        ServerDefinitionVersionStatus.Published,
                        DateTimeOffset.UtcNow,
                        2,
                        [" v1.21.4 ", "Fabric", "1.21.4"]),
                    new ServerDefinitionVersionDetailsEntry(
                        Guid.NewGuid(),
                        "1.0.0",
                        "Older version",
                        ServerDefinitionVersionStatus.Published,
                        DateTimeOffset.UtcNow.AddDays(-1),
                        1,
                        ["1.20.1"])
                ]));
        var provider = new TestGameProvider(
            new Dictionary<string, ExternalGameMetadata>
            {
                ["123"] = new(
                    "Example game",
                    null,
                    null,
                    null,
                    "https://images.example/banner.jpg",
                    null)
            });
        var service = new ServerDefinitionService(repository, [provider]);

        var result = await service.GetDetailsAsync(
            gameId,
            definitionId,
            CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("Example game", result.Game.Name);
        Assert.Equal("https://images.example/banner.jpg", result.Game.BannerImage);
        Assert.Equal(["1.20.1", "1.21.4"], result.SupportedGameVersions);
        Assert.Equal(
            "## Changes\n\n**Markdown** description",
            result.Versions[0].Description);
        Assert.Equal(["1.21.4", "Fabric"], result.Versions[0].Tags);
        Assert.True(result.Versions[0].IsDeployable);
        Assert.Equal(["123"], Assert.Single(provider.RequestedGameIds));
    }

    private static ServerDefinitionVersion CreateVersion(
        ServerDefinition definition,
        string version,
        DateTimeOffset publishedAt,
        string description,
        params string[] tags) =>
        new()
        {
            ServerDefinition = definition,
            Version = version,
            ChangeNotes = description,
            Status = ServerDefinitionVersionStatus.Published,
            Files = TestVersionFiles.Single(),
            PublishedAt = publishedAt,
            ResolvedManifestJson = """{"ready":true}""",
            Tags = tags.ToList()
        };

    private sealed class FakeServerDefinitionRepository(
        ServerDefinitionDetailsEntry? definition) : IServerDefinitionRepository
    {
        public Task<ServerDefinitionDetailsEntry?> GetPublicDetailsAsync(
            Guid gameId,
            Guid serverDefinitionId,
            CancellationToken cancellationToken) =>
            Task.FromResult(
                definition?.GameId == gameId && definition.Id == serverDefinitionId
                    ? definition
                    : null);

        public Task<CreateServerGameEntry?> GetCreateServerDataByDefinitionAsync(
            Guid gameId,
            Guid serverDefinitionId,
            CancellationToken cancellationToken) =>
            Task.FromResult<CreateServerGameEntry?>(null);

        public Task<CreateServerGameEntry?> GetCreateServerDataByVersionAsync(
            Guid gameId,
            Guid serverDefinitionId,
            Guid versionId,
            CancellationToken cancellationToken) =>
            Task.FromResult<CreateServerGameEntry?>(null);
    }

    private sealed class TestGameProvider(
        IReadOnlyDictionary<string, ExternalGameMetadata> metadata)
        : IExternalGameProvider
    {
        public string ProviderName => "igdb";
        public List<IReadOnlyCollection<string>> RequestedGameIds { get; } = [];

        public Task<IReadOnlyDictionary<string, ExternalGameMetadata>> GetGamesAsync(
            IReadOnlyCollection<string> externalGameIds,
            CancellationToken cancellationToken)
        {
            RequestedGameIds.Add(externalGameIds);
            return Task.FromResult(metadata);
        }
    }
}
