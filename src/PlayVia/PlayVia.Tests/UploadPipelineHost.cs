using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Infrastructure;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Tests;

// Real pipeline, real local storage in a temp directory and an in-memory
// database; only the container runtime is replaced by a fake.
internal sealed class UploadPipelineHost : IAsyncDisposable
{
    public const string ManifestJson =
        """
        {
          "fields": [
            { "id": "server-name", "label": "Server name", "type": "text", "default": "Default Name", "section": "Basic" },
            { "id": "max-players", "label": "Maximum players", "type": "number", "default": 20, "section": "Gameplay", "min": 1, "max": 100, "step": 1 }
          ]
        }
        """;

    private UploadPipelineHost(ServiceProvider services, string root, FakeContainerRuntime runtime)
    {
        Services = services;
        Root = root;
        Runtime = runtime;
    }

    public ServiceProvider Services { get; }
    public string Root { get; }
    public FakeContainerRuntime Runtime { get; }

    public string ArtifactDirectory => Path.Combine(Root, "artifacts");
    public string WorkspaceDirectory => Path.Combine(Root, "workspaces");

    public static UploadPipelineHost Create(Action<IServiceCollection>? configure = null)
    {
        var root = Path.Combine(Path.GetTempPath(), "playvia-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:UploadSourceDirectory"] = Path.Combine(root, "incoming"),
                ["Storage:ArtifactStorageDirectory"] = Path.Combine(root, "artifacts"),
                ["Storage:WorkspaceDirectory"] = Path.Combine(root, "workspaces")
            })
            .Build();
        Directory.CreateDirectory(Path.Combine(root, "incoming"));

        var databaseName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<PlayViaDbContext>(options => options.UseInMemoryDatabase(databaseName));
        services.AddVersionUploadInfrastructure(configuration);

        var runtime = new FakeContainerRuntime();
        services.AddSingleton<IContainerRuntime>(runtime);
        configure?.Invoke(services);

        return new UploadPipelineHost(services.BuildServiceProvider(), root, runtime);
    }

    public AsyncServiceScope CreateScope() => Services.CreateAsyncScope();

    public static VersionUploadRequest CreateRequest(
        Stream archive,
        Guid ownerUserId,
        Guid? definitionId = null,
        string version = "1.0.0",
        string manifest = ManifestJson,
        ReadinessProbe? probe = null,
        IReadOnlyDictionary<string, System.Text.Json.JsonElement>? values = null,
        bool publish = true) =>
        new()
        {
            OwnerUserId = ownerUserId,
            ServerDefinitionId = definitionId,
            Version = version,
            PublishOnSuccess = publish,
            UserManifestJson = manifest,
            Archive = archive,
            SmokeTest = new SmokeTestConfiguration(
                values ?? new Dictionary<string, System.Text.Json.JsonElement>(),
                probe ?? new ReadinessProbe(ReadinessProbeKind.ComposeHealthCheck, "game"))
        };

    public IEnumerable<string> StagedOrWorkspaceLeftovers() =>
        Enumerable.Concat(
            Directory.Exists(WorkspaceDirectory)
                ? Directory.EnumerateFileSystemEntries(WorkspaceDirectory)
                : [],
            Directory.Exists(Path.Combine(ArtifactDirectory, ".staging"))
                ? Directory.EnumerateFileSystemEntries(Path.Combine(ArtifactDirectory, ".staging"))
                : []);

    public IReadOnlyList<string> PublishedBlobs() =>
        Directory.Exists(Path.Combine(ArtifactDirectory, "sha256"))
            ? Directory.EnumerateFiles(Path.Combine(ArtifactDirectory, "sha256"), "*", SearchOption.AllDirectories).ToArray()
            : [];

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

internal sealed class FakeContainerRuntime : IContainerRuntime
{
    public List<string> Calls { get; } = [];
    public Func<ContainerDeploymentRequest, Task>? OnStart { get; set; }
    public ContainerRuntimeException? StartFailure { get; set; }
    public ContainerRuntimeException? ReadinessFailure { get; set; }
    public Exception? RemoveFailure { get; set; }
    public Func<CancellationToken, Task>? OnWait { get; set; }

    public async Task<ContainerDeployment> StartAsync(
        ContainerDeploymentRequest request,
        CancellationToken cancellationToken)
    {
        Calls.Add("start");
        if (OnStart is not null)
        {
            await OnStart(request);
        }

        return StartFailure is null
            ? new ContainerDeployment($"playvia-{request.Purpose}-{request.OperationId:N}")
            : throw StartFailure;
    }

    public Task<ContainerDeploymentStatus> InspectAsync(ContainerDeployment deployment, CancellationToken cancellationToken) =>
        Task.FromResult(new ContainerDeploymentStatus([]));

    public async Task WaitUntilReadyAsync(
        ContainerDeployment deployment,
        ReadinessProbe probe,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        Calls.Add("wait");
        if (OnWait is not null)
        {
            await OnWait(cancellationToken);
        }

        if (ReadinessFailure is not null)
        {
            throw ReadinessFailure;
        }
    }

    public Task StopAsync(ContainerDeployment deployment, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task RestartAsync(ContainerDeployment deployment, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<string> GetDiagnosticsAsync(ContainerDeployment deployment, int maxBytes, CancellationToken cancellationToken) =>
        Task.FromResult("diagnostics");

    public Task RemoveAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        Calls.Add("remove");
        return RemoveFailure is null ? Task.CompletedTask : throw RemoveFailure;
    }
}
