using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Tests;

// The real lifecycle services, repositories, storage and Test deployment
// strategy with an in-memory database. The container runtime is a fake (or a
// real Docker runtime for integration tests), and dispatching only records the
// operation so tests decide when the pipeline executes.
internal sealed class ServerLifecycleHost : IAsyncDisposable
{
    public static readonly Guid Owner = Guid.Parse("0199EF20-0000-7000-8000-0000000000D1");
    public static readonly Guid OtherOwner = Guid.Parse("0199EF20-0000-7000-8000-0000000000D2");

    public const string Manifest =
        """
        {
          "fields": [
            { "id": "server-name", "label": "Server name", "type": "text", "default": "Default Name", "section": "Basic", "regex": "^[A-Za-z ]{3,20}$" },
            { "id": "max-players", "label": "Maximum players", "type": "number", "default": 20, "section": "Gameplay", "min": 1, "max": 100, "step": 1 }
          ]
        }
        """;

    public const string Monitoring = """{"game":{"type":"fake-game","service":"game","port":25565}}""";

    private ServerLifecycleHost(
        ServiceProvider services,
        string root,
        FakeContainerRuntime runtime,
        RecordingDispatcher dispatcher,
        FakeGameMonitor gameMonitor,
        ManualTimeProvider clock)
    {
        Services = services;
        Root = root;
        Runtime = runtime;
        Dispatcher = dispatcher;
        GameMonitor = gameMonitor;
        Clock = clock;
    }

    public ServiceProvider Services { get; }
    public string Root { get; }
    public FakeContainerRuntime Runtime { get; }
    public RecordingDispatcher Dispatcher { get; }
    public FakeGameMonitor GameMonitor { get; }
    public ManualTimeProvider Clock { get; }
    public string ServerDirectory => Path.Combine(Root, "servers");

    public static ServerLifecycleHost Create(
        Action<IServiceCollection>? configure = null,
        bool testHostingEnabled = true,
        IReadOnlyDictionary<string, string?>? settings = null)
    {
        var root = Path.Combine(Path.GetTempPath(), "playvia-lifecycle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "incoming"));

        var values = new Dictionary<string, string?>
        {
            ["Storage:UploadSourceDirectory"] = Path.Combine(root, "incoming"),
            ["Storage:ArtifactStorageDirectory"] = Path.Combine(root, "artifacts"),
            ["Storage:WorkspaceDirectory"] = Path.Combine(root, "workspaces"),
            ["ServerLifecycle:TestHostingEnabled"] = testHostingEnabled.ToString(),
            ["ServerLifecycle:MonitoringCacheDuration"] = "00:00:00"
        };
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            values[key] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var databaseName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<PlayViaDbContext>(options => options.UseInMemoryDatabase(databaseName));
        services.AddVersionUploadInfrastructure(configuration);
        services.AddServerLifecycleInfrastructure(configuration);

        var clock = new ManualTimeProvider();
        services.AddSingleton<TimeProvider>(clock);
        var runtime = new FakeContainerRuntime();
        services.AddSingleton<IContainerRuntime>(runtime);
        var dispatcher = new RecordingDispatcher();
        services.AddSingleton<IServerOperationDispatcher>(dispatcher);
        var gameMonitor = new FakeGameMonitor();
        services.AddSingleton<IGameMonitor>(gameMonitor);
        configure?.Invoke(services);

        var provider = services.BuildServiceProvider();
        UploadPipelineHost.EnsureReferenceData(provider);
        return new ServerLifecycleHost(provider, root, runtime, dispatcher, gameMonitor, clock);
    }

    public AsyncServiceScope CreateScope() => Services.CreateAsyncScope();

    // A published, public, deployable version created through the real upload pipeline.
    public async Task<Guid> PublishVersionAsync(
        string? monitoring = Monitoring,
        string compose = ZipBuilder.Compose,
        string version = "1.0.0",
        string? adapter = null,
        PublisherType publisher = PublisherType.Community,
        ReadinessProbe? probe = null)
    {
        Guid definitionId;
        await using (var scope = CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
            var game = await database.Games.FirstOrDefaultAsync();
            if (game is null)
            {
                game = new Game { ExternalProvider = "igdb", ExternalGameId = "121" };
                database.Games.Add(game);
            }

            var definition = new ServerDefinition
            {
                OwnerUserId = OtherOwner,
                GameId = game.Id,
                Name = "Sample definition",
                Slug = "sample-" + Guid.NewGuid().ToString("N")[..8],
                Description = "d",
                Status = ServerDefinitionStatus.Published,
                Visibility = ServerDefinitionVisibility.Public,
                PublisherType = publisher
            };
            database.ServerDefinitions.Add(definition);
            await database.SaveChangesAsync();
            definitionId = definition.Id;
        }

        using var archive = ZipBuilder.Create(("docker-compose.yml", compose));
        await using (var scope = CreateScope())
        {
            var request = UploadPipelineHost.CreateRequest(
                archive, OtherOwner, definitionId, version, Manifest, probe) with
            {
                MonitoringConfigurationJson = monitoring,
                AdapterConfigurationJson = adapter
            };
            var result = await scope.ServiceProvider.GetRequiredService<IVersionUploadPipeline>()
                .UploadAsync(request, default);
            Assert.True(result.Succeeded, result.ErrorMessage);
            Runtime.Calls.Clear();
            return result.ServerDefinitionVersionId!.Value;
        }
    }

    public static CreateServerRequest CreateRequest(
        Guid versionId,
        string name = "My Server",
        IReadOnlyDictionary<string, JsonElement>? configuration = null,
        HostingMode mode = HostingMode.Test,
        string? idempotencyKey = null,
        Guid? draftId = null) =>
        new(
            versionId,
            name,
            configuration ?? new Dictionary<string, JsonElement>
            {
                ["server-name"] = JsonSerializer.SerializeToElement("Hello World"),
                ["max-players"] = JsonSerializer.SerializeToElement(8)
            },
            mode,
            DraftId: draftId,
            IdempotencyKey: idempotencyKey);

    public async Task<ServerOperationAcceptedDto> CreateServerAsync(
        Guid versionId,
        Guid? owner = null,
        CreateServerRequest? request = null)
    {
        await using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IServerLifecycleService>()
            .CreateAsync(owner ?? Owner, request ?? CreateRequest(versionId), default);
    }

    public async Task<ServerOperationAcceptedDto> RequestAsync(
        Guid serverId,
        ServerOperationType type,
        Guid? owner = null,
        string? idempotencyKey = null)
    {
        await using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IServerLifecycleService>()
            .RequestOperationAsync(owner ?? Owner, serverId, type, idempotencyKey, default);
    }

    public async Task ExecuteAsync(Guid operationId, CancellationToken cancellationToken = default)
    {
        await using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<IServerLifecyclePipeline>()
            .ExecuteAsync(operationId, cancellationToken);
    }

    public async Task<ServerOperationAcceptedDto> CreateRunningServerAsync(Guid versionId)
    {
        var accepted = await CreateServerAsync(versionId);
        await ExecuteAsync(accepted.OperationId);
        var operation = await OperationAsync(accepted.OperationId);
        Assert.Equal(ServerOperationStatus.Succeeded, operation.Status);
        return accepted;
    }

    public async Task<ServerOperation> OperationAsync(Guid operationId)
    {
        await using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<PlayViaDbContext>()
            .ServerOperations.AsNoTracking().SingleAsync(item => item.Id == operationId);
    }

    public async Task<ServerInstance> InstanceAsync(Guid serverId)
    {
        await using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<PlayViaDbContext>()
            .ServerInstances.AsNoTracking().SingleAsync(item => item.Id == serverId);
    }

    public async Task<MyServersOverviewDto> OverviewAsync(Guid? owner = null)
    {
        await using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMyServersService>()
            .GetOverviewAsync(owner ?? Owner, default);
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

internal sealed class RecordingDispatcher : IServerOperationDispatcher
{
    public List<Guid> Dispatched { get; } = [];
    public bool Fail { get; set; }

    public void Dispatch(Guid operationId)
    {
        if (Fail)
        {
            throw new InvalidOperationException("Queue unavailable.");
        }

        Dispatched.Add(operationId);
    }
}

internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset? now;

    public DateTimeOffset Now
    {
        get => now ?? DateTimeOffset.UtcNow;
        set => now = value;
    }

    public override DateTimeOffset GetUtcNow() => Now;
}

internal class FakeGameMonitor(string type = "fake-game") : IGameMonitor
{
    public string Type => type;
    public List<GameMonitorEndpoint> Endpoints { get; } = [];
    public Func<GameMonitorEndpoint, GameMonitorSnapshot>? Respond { get; set; }

    public IReadOnlyList<ServerIssue> ValidateSettings(JsonElement settings) => [];

    public Task<GameMonitorSnapshot> GetSnapshotAsync(
        GameMonitorEndpoint endpoint,
        JsonElement settings,
        CancellationToken cancellationToken)
    {
        Endpoints.Add(endpoint);
        return Task.FromResult(Respond?.Invoke(endpoint)
            ?? new GameMonitorSnapshot(
                Application.Dtos.Servers.MonitoringAvailability.Available,
                null,
                OnlinePlayers: 3,
                MaxPlayers: 8,
                Version: "1.21",
                ObservedAt: DateTimeOffset.UtcNow));
    }
}
