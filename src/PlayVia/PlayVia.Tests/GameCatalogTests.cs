using Microsoft.EntityFrameworkCore;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Games;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Tests;

public sealed class GameCatalogTests
{
    [Fact]
    public async Task RepositoryReturnsActiveGamesAndCountsOnlyPublicPublishedDefinitions()
    {
        var options = new DbContextOptionsBuilder<PlayViaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var database = new PlayViaDbContext(options);
        var activeGame = CreateGame("active", isActive: true);
        var inactiveGame = CreateGame("inactive", isActive: false);
        var publishedPlatformDefinition = CreateDefinition(
            activeGame,
            PublisherType.Platform);
        var publishedCommunityDefinition = CreateDefinition(
            activeGame,
            PublisherType.Community);
        var publishedDefinitionWithoutVersion = CreateDefinition(
            activeGame,
            PublisherType.Community);
        database.Games.AddRange(activeGame, inactiveGame);
        database.ServerDefinitions.AddRange(
            publishedPlatformDefinition,
            publishedCommunityDefinition,
            publishedDefinitionWithoutVersion,
            CreateDefinition(
                activeGame,
                PublisherType.Platform,
                ServerDefinitionVisibility.Private),
            CreateDefinition(
                activeGame,
                PublisherType.Community,
                status: ServerDefinitionStatus.Draft),
            CreateDefinition(
                activeGame,
                PublisherType.Community,
                ServerDefinitionVisibility.Unlisted),
            CreateDefinition(
                activeGame,
                PublisherType.Platform,
                status: ServerDefinitionStatus.Archived),
            CreateDefinition(inactiveGame, PublisherType.Platform));
        database.ServerDefinitionVersions.AddRange(
            CreatePublishedVersion(publishedPlatformDefinition),
            CreatePublishedVersion(publishedCommunityDefinition));
        await database.SaveChangesAsync();

        var repository = new GameCatalogRepository(database);
        var games = await repository.GetActiveGamesAsync(CancellationToken.None);

        var result = Assert.Single(games);
        Assert.Equal(activeGame.Id, result.Game.Id);
        Assert.Equal(1, result.OfficialDefinitionCount);
        Assert.Equal(1, result.CommunityDefinitionCount);
        Assert.Null(await repository.GetActiveGameByIdAsync(
            inactiveGame.Id,
            CancellationToken.None));
    }

    [Fact]
    public async Task ServiceDispatchesMetadataByProviderAndMapsCountsAndMetadata()
    {
        var igdbGame = CreateGame("100", "igdb");
        var otherGame = CreateGame("200", "catalog");
        var repository = new FakeGameCatalogRepository(
        [
            new GameCatalogEntry(igdbGame, 3, 8),
            new GameCatalogEntry(otherGame, 2, 4)
        ]);
        var igdb = new FakeGameProvider(
            "igdb",
            new Dictionary<string, ExternalGameMetadata>
            {
                ["100"] = new(
                    "Example Game",
                    "A game description.",
                    ["Tag 1", "Tag 2", "Tag 3", "Tag 4", "Tag 5", "Tag 6"],
                    "https://images.example/cover.jpg",
                    "https://images.example/banner.jpg",
                    "Adventure")
            });
        var catalog = new FakeGameProvider(
            "catalog",
            new Dictionary<string, ExternalGameMetadata>());
        var service = new GameService(repository, [igdb, catalog]);

        var games = await service.GetAllAsync(CancellationToken.None);

        Assert.Equal(["100"], Assert.Single(igdb.RequestedIds));
        Assert.Equal(["200"], Assert.Single(catalog.RequestedIds));
        var mapped = Assert.Single(games, game => game.Id == igdbGame.Id.ToString("D"));
        Assert.Equal("Example Game", mapped.Name);
        Assert.Equal("A game description.", mapped.Description);
        Assert.Equal(5, mapped.Tags.Count);
        Assert.Equal("Adventure", mapped.Genre);
        Assert.Equal(3, mapped.OfficialDefinitionCount);
        Assert.Equal(8, mapped.CommunityDefinitionCount);
        Assert.Equal("N/A", Assert.Single(mapped.Versions));
    }

    [Fact]
    public async Task ServiceUsesSafeEmptyMetadataWhenProviderHasNoMatch()
    {
        var game = CreateGame("missing");
        var repository = new FakeGameCatalogRepository(
        [
            new GameCatalogEntry(game, 0, 0)
        ]);
        var provider = new FakeGameProvider(
            "igdb",
            new Dictionary<string, ExternalGameMetadata>());
        var service = new GameService(repository, [provider]);

        var result = Assert.Single(await service.GetAllAsync(CancellationToken.None));

        Assert.Equal(string.Empty, result.Name);
        Assert.Equal(string.Empty, result.Description);
        Assert.Empty(result.Tags);
        Assert.Equal(string.Empty, result.CoverImage);
        Assert.Equal(string.Empty, result.BannerImage);
        Assert.Equal(string.Empty, result.Genre);
    }

    private static Game CreateGame(
        string externalGameId,
        string provider = "igdb",
        bool isActive = true) =>
        new()
        {
            ExternalGameId = externalGameId,
            ExternalProvider = provider,
            IsActive = isActive
        };

    private static ServerDefinition CreateDefinition(
        Game game,
        PublisherType publisherType,
        ServerDefinitionVisibility visibility = ServerDefinitionVisibility.Public,
        ServerDefinitionStatus status = ServerDefinitionStatus.Published) =>
        new()
        {
            GameId = game.Id,
            Game = game,
            PublisherType = publisherType,
            Visibility = visibility,
            Status = status
        };

    private static ServerDefinitionVersion CreatePublishedVersion(
        ServerDefinition definition) =>
        new()
        {
            ServerDefinitionId = definition.Id,
            ServerDefinition = definition,
            Status = ServerDefinitionVersionStatus.Published,
            ArtifactId = Guid.NewGuid(),
            PublishedAt = DateTimeOffset.UtcNow,
            ResolvedManifestJson = """{"ready":true}"""
        };

    private sealed class FakeGameCatalogRepository(
        IReadOnlyList<GameCatalogEntry> games) : IGameCatalogRepository
    {
        public Task<IReadOnlyList<GameCatalogEntry>> GetActiveGamesAsync(
            CancellationToken cancellationToken) => Task.FromResult(games);

        public Task<GameCatalogEntry?> GetActiveGameByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult(games.FirstOrDefault(entry => entry.Game.Id == id));
    }

    private sealed class FakeGameProvider(
        string providerName,
        IReadOnlyDictionary<string, ExternalGameMetadata> metadata)
        : IExternalGameProvider
    {
        public string ProviderName => providerName;
        public List<IReadOnlyCollection<string>> RequestedIds { get; } = [];

        public Task<IReadOnlyDictionary<string, ExternalGameMetadata>> GetGamesAsync(
            IReadOnlyCollection<string> externalGameIds,
            CancellationToken cancellationToken)
        {
            RequestedIds.Add(externalGameIds);
            return Task.FromResult(metadata);
        }
    }
}
