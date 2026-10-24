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
    public async Task EntityPrimaryKeysUseUuidV7WhenUnsetAndPreserveAssignedIds()
    {
        var options = new DbContextOptionsBuilder<PlayViaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var database = new PlayViaDbContext(options);
        var assignedId = Guid.NewGuid();
        var assigned = new Game
        {
            Id = assignedId,
            ExternalGameId = "assigned"
        };
        var generated = new Game
        {
            Id = Guid.Empty,
            ExternalGameId = "generated"
        };
        database.Games.AddRange(assigned, generated);

        await database.SaveChangesAsync();

        Assert.Equal(assignedId, assigned.Id);
        Assert.Equal('7', generated.Id.ToString("D")[14]);
        var idProperty = database.Model
            .FindEntityType(typeof(Game))!
            .FindProperty(nameof(Entity.Id))!;
        Assert.Equal("uuidv7()", idProperty.GetDefaultValueSql());
        var gameType = database.Model.FindEntityType(typeof(Game))!;
        Assert.NotNull(gameType.FindNavigation(nameof(Game.ServerDefinitions)));
        var createdBy = gameType.FindNavigation(nameof(Entity.CreatedByUser))!;
        Assert.Equal(
            nameof(Entity.CreatedByUserId),
            Assert.Single(createdBy.ForeignKey.Properties).Name);
        Assert.Equal(nameof(ApplicationUser.CreatedGames), createdBy.Inverse?.Name);
        var definitionType = database.Model
            .FindEntityType(typeof(ServerDefinition))!;
        Assert.NotNull(
            definitionType.FindNavigation(nameof(ServerDefinition.Versions)));
        var versionType = database.Model
            .FindEntityType(typeof(ServerDefinitionVersion))!;
        var versionTags = versionType.FindProperty(
            nameof(ServerDefinitionVersion.Tags))!;
        Assert.Equal(
            "text[]",
            versionTags.FindAnnotation("Relational:ColumnType")?.Value);
        Assert.Equal(
            "ARRAY[]::text[]",
            versionTags.FindAnnotation("Relational:DefaultValueSql")?.Value);
        Assert.Equal(
            "text",
            versionType.FindProperty(nameof(ServerDefinitionVersion.ChangeNotes))!
                .FindAnnotation("Relational:ColumnType")?.Value);
    }

    [Fact]
    public async Task RepositoryReturnsActiveGamesAndCountsOnlyPublicPublishedDefinitions()
    {
        var options = new DbContextOptionsBuilder<PlayViaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var database = new PlayViaDbContext(options);
        var activeGame = CreateGame("active", isActive: true);
        var inactiveGame = CreateGame("inactive", isActive: false);
        var owner = CreateUser();
        var publishedPlatformDefinition = CreateDefinition(
            activeGame,
            owner,
            PublisherType.Platform);
        var publishedCommunityDefinition = CreateDefinition(
            activeGame,
            owner,
            PublisherType.Community);
        var publishedDefinitionWithoutVersion = CreateDefinition(
            activeGame,
            owner,
            PublisherType.Community);
        database.Users.Add(owner);
        database.Games.AddRange(activeGame, inactiveGame);
        var privateDefinition = CreateDefinition(
            activeGame,
            owner,
            PublisherType.Platform,
            ServerDefinitionVisibility.Private);
        database.ServerDefinitions.AddRange(
            publishedPlatformDefinition,
            publishedCommunityDefinition,
            publishedDefinitionWithoutVersion,
            privateDefinition,
            CreateDefinition(
                activeGame,
                owner,
                PublisherType.Community,
                status: ServerDefinitionStatus.Draft),
            CreateDefinition(
                activeGame,
                owner,
                PublisherType.Community,
                ServerDefinitionVisibility.Unlisted),
            CreateDefinition(
                activeGame,
                owner,
                PublisherType.Platform,
                status: ServerDefinitionStatus.Archived),
            CreateDefinition(inactiveGame, owner, PublisherType.Platform));
        database.ServerDefinitionVersions.AddRange(
            CreatePublishedVersion(
                publishedPlatformDefinition,
                "1.21.1",
                new DateTimeOffset(2026, 10, 2, 0, 0, 0, TimeSpan.Zero),
                " 1.21.4 ",
                "Java",
                "v1.20.1",
                "1.21.4"),
            CreatePublishedVersion(
                publishedCommunityDefinition,
                "1.20.4",
                new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero),
                "1.20.4",
                "Survival"),
            CreatePublishedVersion(
                privateDefinition,
                "9.9.9",
                new DateTimeOffset(2026, 10, 3, 0, 0, 0, TimeSpan.Zero),
                "9.9.9"));
        await database.SaveChangesAsync();

        var repository = new GameCatalogRepository(database);
        var games = await repository.GetActiveGamesAsync(CancellationToken.None);

        var result = Assert.Single(games);
        Assert.Equal(activeGame.Id, result.Id);
        Assert.Equal(1, result.OfficialDefinitionCount);
        Assert.Equal(1, result.CommunityDefinitionCount);
        Assert.Equal(["1.21.1", "1.20.4"], result.Versions);
        Assert.Equal(
            ["1.20.1", "1.20.4", "1.21.4"],
            result.SupportedGameVersions);
        var details = await repository.GetActiveGameDetailsByIdAsync(
            activeGame.Id,
            CancellationToken.None);
        Assert.NotNull(details);
        Assert.Equal(2, details.ServerDefinitions.Count);
        Assert.All(
            details.ServerDefinitions,
            definition => Assert.Equal(1, definition.PublishedVersionsCount));
        Assert.Equal(
            "1.21.1",
            Assert.Single(details.ServerDefinitions,
                definition => definition.PublisherType == PublisherType.Platform)
            .LatestPublishedVersion?.Version);
        Assert.Equal(
            ["1.20.1", "1.20.4", "1.21.4"],
            details.Game.SupportedGameVersions);
        Assert.Equal(
            ["1.20.1", "1.21.4"],
            Assert.Single(
                details.ServerDefinitions,
                definition => definition.PublisherType == PublisherType.Platform)
                .SupportedGameVersions);
        Assert.Equal(
            ["Java"],
            Assert.Single(
                details.ServerDefinitions,
                definition => definition.PublisherType == PublisherType.Platform)
                .Tags);
        Assert.Equal(
            ["Survival"],
            Assert.Single(
                details.ServerDefinitions,
                definition => definition.PublisherType == PublisherType.Community)
                .Tags);
        Assert.Null(await repository.GetActiveGameDetailsByIdAsync(
            inactiveGame.Id,
            CancellationToken.None));
    }

    [Fact]
    public async Task RepositoryReturnsEmptyDefinitionCollectionForGamesWithoutDefinitions()
    {
        var options = new DbContextOptionsBuilder<PlayViaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var database = new PlayViaDbContext(options);
        var game = CreateGame("empty");
        database.Games.Add(game);
        await database.SaveChangesAsync();

        var repository = new GameCatalogRepository(database);
        var details = await repository.GetActiveGameDetailsByIdAsync(
            game.Id,
            CancellationToken.None);

        Assert.NotNull(details);
        Assert.Empty(details.ServerDefinitions);
        Assert.Equal(0, details.Game.OfficialDefinitionCount);
        Assert.Equal(0, details.Game.CommunityDefinitionCount);
    }

    [Fact]
    public async Task CreateServerGameQueryReturnsOnlyPublicPublishedDefinitionsAndVersions()
    {
        var options = new DbContextOptionsBuilder<PlayViaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var database = new PlayViaDbContext(options);
        var game = CreateGame("wizard-game");
        var owner = CreateUser();
        var publicDefinition = CreateDefinition(
            game,
            owner,
            PublisherType.Community);
        publicDefinition.Name = "Selectable";
        var privateDefinition = CreateDefinition(
            game,
            owner,
            PublisherType.Platform,
            ServerDefinitionVisibility.Private);
        var draftDefinition = CreateDefinition(
            game,
            owner,
            PublisherType.Platform,
            status: ServerDefinitionStatus.Draft);
        database.Users.Add(owner);
        database.Games.Add(game);
        database.ServerDefinitions.AddRange(
            publicDefinition,
            privateDefinition,
            draftDefinition);
        database.ServerDefinitionVersions.AddRange(
            CreatePublishedVersion(publicDefinition, "1.0.0"),
            CreatePublishedVersion(privateDefinition, "1.0.0"),
            CreatePublishedVersion(draftDefinition, "1.0.0"));
        await database.SaveChangesAsync();
        var repository = new GameCatalogRepository(database);

        var result = await repository.GetCreateServerDataByGameAsync(
            game.Id,
            CancellationToken.None);

        Assert.NotNull(result);
        var definition = Assert.Single(result.ServerDefinitions);
        Assert.Equal("Selectable", definition.Name);
        Assert.Equal("Catalog Owner", definition.Publisher);
        Assert.Equal("1.0.0", Assert.Single(definition.Versions).Version);
        Assert.Null(await repository.GetCreateServerDataByGameAsync(
            Guid.NewGuid(),
            CancellationToken.None));
    }

    [Fact]
    public async Task ServiceDispatchesMetadataByProviderAndMapsCountsAndMetadata()
    {
        var igdbGame = CreateGame("100", "igdb");
        var otherGame = CreateGame("200", "catalog");
        var repository = new FakeGameCatalogRepository(
        [
            new GameCatalogEntry(
                igdbGame.Id,
                igdbGame.ExternalProvider,
                igdbGame.ExternalGameId,
                3,
                8,
                ["1.21.1"],
                ["1.21.4", "1.20.1"]),
            new GameCatalogEntry(
                otherGame.Id,
                otherGame.ExternalProvider,
                otherGame.ExternalGameId,
                2,
                4,
                [],
                [])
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
        var mapped = Assert.Single(games, game => game.Id == igdbGame.Id);
        Assert.Equal("Example Game", mapped.Name);
        Assert.Equal("A game description.", mapped.Description);
        Assert.Equal(5, mapped.Tags.Count);
        Assert.Equal("Adventure", mapped.Genre);
        Assert.Equal(3, mapped.OfficialDefinitionCount);
        Assert.Equal(8, mapped.CommunityDefinitionCount);
        Assert.Equal("1.21.1", Assert.Single(mapped.Versions));
        Assert.Equal(["1.21.4", "1.20.1"], mapped.SupportedGameVersions);
    }

    [Fact]
    public async Task ServiceUsesSafeEmptyMetadataWhenProviderHasNoMatch()
    {
        var game = CreateGame("missing");
        var repository = new FakeGameCatalogRepository(
        [
            new GameCatalogEntry(
                game.Id,
                game.ExternalProvider,
                game.ExternalGameId,
                0,
                0,
                [],
                [])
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

    [Fact]
    public async Task ServiceMapsGameDetailsAndPublishedDefinitionVersions()
    {
        var game = CreateGame("100");
        var catalogGame = new GameCatalogEntry(
            game.Id,
            game.ExternalProvider,
            game.ExternalGameId,
            1,
            0,
            [],
            ["1.20.4"]);
        var latestVersion = new PublishedVersionCatalogEntry(
            Guid.NewGuid(),
            "1.21.1",
            DateTimeOffset.UtcNow);
        var catalog = new GameDetailsCatalogEntry(
            catalogGame,
            [
                new ServerDefinitionCatalogEntry(
                    Guid.NewGuid(),
                    "Official",
                    "A server definition.",
                    "PlayVia",
                    PublisherType.Platform,
                    ServerDefinitionStatus.Published,
                    ServerDefinitionVisibility.Public,
                    1,
                    ["1.20.4"],
                    ["Fabric"],
                    latestVersion)
            ]);
        var provider = new FakeGameProvider(
            "igdb",
            new Dictionary<string, ExternalGameMetadata>());
        var service = new GameService(
            new FakeGameCatalogRepository([catalogGame], catalog),
            [provider]);

        var result = await service.GetDetailsByIdAsync(
            game.Id,
            CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(game.Id, result.Id);
        Assert.Equal(1, result.OfficialDefinitionCount);
        var definition = Assert.Single(result.ServerDefinitions);
        Assert.Equal("PlayVia", definition.Publisher);
        Assert.Equal(1, definition.PublishedVersionsCount);
        Assert.Equal(["1.20.4"], definition.SupportedGameVersions);
        Assert.Equal(["Fabric"], definition.Tags);
        Assert.Equal("1.21.1", definition.LatestPublishedVersion?.Version);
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

    private static ApplicationUser CreateUser() =>
        new()
        {
            DisplayName = "Catalog Owner",
            NormalizedDisplayName = "CATALOG OWNER"
        };

    private static ServerDefinition CreateDefinition(
        Game game,
        ApplicationUser owner,
        PublisherType publisherType,
        ServerDefinitionVisibility visibility = ServerDefinitionVisibility.Public,
        ServerDefinitionStatus status = ServerDefinitionStatus.Published) =>
        new()
        {
            OwnerUserId = owner.Id,
            OwnerUser = owner,
            GameId = game.Id,
            Game = game,
            PublisherType = publisherType,
            Visibility = visibility,
            Status = status
        };

    private static ServerDefinitionVersion CreatePublishedVersion(
        ServerDefinition definition,
        string version = "1.0.0",
        DateTimeOffset? publishedAt = null,
        params string[] tags) =>
        new()
        {
            ServerDefinitionId = definition.Id,
            ServerDefinition = definition,
            Version = version,
            Status = ServerDefinitionVersionStatus.Published,
            Files = TestVersionFiles.Single(),
            PublishedAt = publishedAt ?? DateTimeOffset.UtcNow,
            ResolvedManifestJson = """{"ready":true}""",
            Tags = tags.ToList()
        };

    private sealed class FakeGameCatalogRepository(
        IReadOnlyList<GameCatalogEntry> games,
        GameDetailsCatalogEntry? details = null) : IGameCatalogRepository
    {
        public Task<IReadOnlyList<GameCatalogEntry>> GetActiveGamesAsync(
            CancellationToken cancellationToken) => Task.FromResult(games);

        public Task<GameDetailsCatalogEntry?> GetActiveGameDetailsByIdAsync(
            Guid id,
            CancellationToken cancellationToken) =>
            Task.FromResult(
                details?.Game.Id == id
                    ? details
                    : games.FirstOrDefault(entry => entry.Id == id) is { } game
                        ? new GameDetailsCatalogEntry(game, [])
                        : null);

        public Task<CreateServerGameEntry?> GetCreateServerDataByGameAsync(
            Guid gameId,
            CancellationToken cancellationToken) =>
            Task.FromResult<CreateServerGameEntry?>(null);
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
