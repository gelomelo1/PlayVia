using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;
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

        var provider = services.BuildServiceProvider();
        EnsureReferenceData(provider);
        return new UploadPipelineHost(provider, root, runtime);
    }

    public AsyncServiceScope CreateScope() => Services.CreateAsyncScope();

    // The in-memory provider applies migration seed data (such as the adapter
    // registry) only when the database is created explicitly.
    public static void EnsureReferenceData(IServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<PlayViaDbContext>().Database.EnsureCreated();
    }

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

    // Long-lived deployments (server instances): project name -> running.
    public Dictionary<string, bool> Deployments { get; } = [];
    public Func<ContainerDeploymentRequest, Task>? OnCreate { get; set; }
    public ContainerRuntimeException? CreateFailure { get; set; }
    public ContainerRuntimeException? StartExistingFailure { get; set; }
    public ContainerRuntimeException? StopFailure { get; set; }
    public ContainerRuntimeException? InspectFailure { get; set; }
    public bool StopLeavesRunning { get; set; }
    // The exit code a stopped container reports (137: killed after the grace period).
    public int? StoppedExitCode { get; set; } = 0;
    public int GamePort { get; set; } = 40000;
    public string ServiceName { get; set; } = "game";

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
            ? new ContainerDeployment(Name(request))
            : throw StartFailure;
    }

    public async Task<ContainerDeployment> CreateAsync(
        ContainerDeploymentRequest request,
        CancellationToken cancellationToken)
    {
        Calls.Add("create");
        if (OnCreate is not null)
        {
            await OnCreate(request);
        }

        if (CreateFailure is not null)
        {
            throw CreateFailure;
        }

        Deployments.TryAdd(Name(request), false);
        return new ContainerDeployment(Name(request));
    }

    public Task<ContainerDeployment> AttachAsync(
        ContainerDeploymentRequest request,
        CancellationToken cancellationToken)
    {
        Calls.Add("attach");
        return Task.FromResult(new ContainerDeployment(Name(request)));
    }

    public Task StartExistingAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        Calls.Add("start-existing");
        if (StartExistingFailure is not null)
        {
            throw StartExistingFailure;
        }

        Deployments[deployment.ProjectName] = true;
        return Task.CompletedTask;
    }

    public Task<ContainerResourceUsage> GetResourceUsageAsync(
        ContainerDeployment deployment,
        CancellationToken cancellationToken) =>
        Task.FromResult(new ContainerResourceUsage(1.5, 100 * 1024 * 1024, 2L * 1024 * 1024 * 1024));

    public Task<ContainerDeploymentStatus> InspectAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        Calls.Add("inspect");
        if (InspectFailure is not null)
        {
            throw InspectFailure;
        }

        return Task.FromResult(new ContainerDeploymentStatus(
            Deployments.TryGetValue(deployment.ProjectName, out var running)
                ?
                [
                    new ContainerServiceStatus(
                        ServiceName,
                        running ? "running" : "exited",
                        ContainerHealth.None,
                        running ? new Dictionary<int, int> { [25565] = GamePort } : new Dictionary<int, int>(),
                        running ? null : StoppedExitCode)
                ]
                : []));
    }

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

    public Task StopAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        Calls.Add("stop");
        if (StopFailure is not null)
        {
            throw StopFailure;
        }

        if (!StopLeavesRunning && Deployments.ContainsKey(deployment.ProjectName))
        {
            Deployments[deployment.ProjectName] = false;
        }

        return Task.CompletedTask;
    }

    public Task RestartAsync(ContainerDeployment deployment, CancellationToken cancellationToken) => Task.CompletedTask;

    // Named volumes per deployment, a fake filesystem shared by the service's
    // containers, and every command run through exec or utility containers.
    public Dictionary<string, List<string>> Volumes { get; } = [];
    public SortedSet<string> Files { get; } = new(StringComparer.Ordinal);
    public SortedSet<string> Directories { get; } = new(StringComparer.Ordinal) { "/", "/data" };
    public List<(string Kind, IReadOnlyList<string> Arguments)> Commands { get; } = [];
    public List<(string Source, string Target, IReadOnlyList<string> Files)> Copies { get; } = [];
    public Func<IReadOnlyList<string>, ContainerCommandResult?>? OnExec { get; set; }
    public bool RecreateDropsVolumes { get; set; }
    public TimeSpan? LastStopGracePeriod { get; private set; }

    public Task StopAsync(ContainerDeployment deployment, TimeSpan gracePeriod, CancellationToken cancellationToken)
    {
        LastStopGracePeriod = gracePeriod;
        return StopAsync(deployment, cancellationToken);
    }

    public Task KillAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        Calls.Add("kill");
        if (Deployments.ContainsKey(deployment.ProjectName))
        {
            Deployments[deployment.ProjectName] = false;
        }

        return Task.CompletedTask;
    }

    public async Task<ContainerDeployment> RecreateAsync(ContainerDeploymentRequest request, CancellationToken cancellationToken)
    {
        Calls.Add("recreate");
        if (OnCreate is not null)
        {
            await OnCreate(request);
        }

        if (CreateFailure is not null)
        {
            throw CreateFailure;
        }

        var name = Name(request);
        Deployments[name] = false;
        if (RecreateDropsVolumes)
        {
            Volumes[name] = [name + "_replacement"];
        }

        return new ContainerDeployment(name);
    }

    public Task<IReadOnlyList<string>> ListVolumesAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        if (!Volumes.TryGetValue(deployment.ProjectName, out var volumes))
        {
            volumes = Deployments.ContainsKey(deployment.ProjectName) ? [deployment.ProjectName + "_data"] : [];
            Volumes[deployment.ProjectName] = volumes;
        }

        return Task.FromResult<IReadOnlyList<string>>(volumes.ToArray());
    }

    public Task<ContainerCommandResult> ExecAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        Commands.Add(("exec", arguments));
        if (!Deployments.TryGetValue(deployment.ProjectName, out var running) || !running)
        {
            return Task.FromResult(new ContainerCommandResult(1, string.Empty, false));
        }

        return Task.FromResult(OnExec?.Invoke(arguments) ?? RunFileCommand(arguments));
    }

    // Runs before a utility command, for example to simulate a slow container.
    public Func<CancellationToken, Task>? BeforeUtility { get; set; }

    public async Task<ContainerCommandResult> RunUtilityAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        Commands.Add(("run", arguments));
        if (BeforeUtility is not null)
        {
            await BeforeUtility(cancellationToken);
        }

        return OnExec?.Invoke(arguments) ?? RunFileCommand(arguments);
    }

    public async Task CopyToServiceAsync(
        ContainerDeployment deployment,
        string service,
        IWorkspaceDirectory source,
        string sourcePath,
        string containerPath,
        CancellationToken cancellationToken)
    {
        var root = ((PlayVia.Infrastructure.Workspaces.LocalWorkspaceDirectory)source).GetType()
            .GetProperty("ContentPath", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(source) as string;
        var copied = new List<string>();
        if (sourcePath == ".")
        {
            Directories.Add(containerPath);
            foreach (var file in Directory.EnumerateFiles(root!, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(root!, file).Replace('\\', '/');
                AddFile(containerPath + "/" + relative);
                copied.Add(relative);
            }
        }
        else
        {
            await using var stream = await source.OpenReadAsync(sourcePath, cancellationToken);
            AddFile(containerPath);
            copied.Add(sourcePath);
        }

        Copies.Add((sourcePath, containerPath, copied));
    }

    private void AddFile(string path)
    {
        Files.Add(path);
        for (var parent = Parent(path); parent.Length > 0; parent = Parent(parent))
        {
            Directories.Add(parent);
        }
    }

    private static string Parent(string path)
    {
        var index = path.LastIndexOf('/');
        return index <= 0 ? string.Empty : path[..index];
    }

    // A small model of mkdir -p, mv -n -T, chown and the find listings that
    // ContainerFileCommands produces.
    private ContainerCommandResult RunFileCommand(IReadOnlyList<string> arguments)
    {
        var operands = arguments.SkipWhile(argument => argument != "--").Skip(1).ToArray();
        switch (arguments[0])
        {
            case "mkdir":
                foreach (var path in operands)
                {
                    for (var current = path; current.Length > 0; current = Parent(current))
                    {
                        Directories.Add(current);
                    }
                }

                return new ContainerCommandResult(0, string.Empty, false);
            case "chown":
                return new ContainerCommandResult(0, string.Empty, false);
            case "rm":
            {
                var path = operands[0];
                Files.RemoveWhere(item => item == path || item.StartsWith(path + "/", StringComparison.Ordinal));
                Directories.RemoveWhere(item => item == path || item.StartsWith(path + "/", StringComparison.Ordinal));
                return new ContainerCommandResult(0, string.Empty, false);
            }
            case "mv":
            {
                var (from, to) = (operands[0], operands[1]);
                var isDirectory = Directories.Contains(from);
                if (Files.Contains(to) || Directories.Contains(to) || !isDirectory && !Files.Contains(from) ||
                    !Directories.Contains(Parent(to)))
                {
                    return new ContainerCommandResult(1, string.Empty, false);
                }

                foreach (var file in Files.Where(item => item == from || item.StartsWith(from + "/", StringComparison.Ordinal)).ToArray())
                {
                    Files.Remove(file);
                    Files.Add(to + file[from.Length..]);
                }

                foreach (var directory in Directories.Where(item => item == from || item.StartsWith(from + "/", StringComparison.Ordinal)).ToArray())
                {
                    Directories.Remove(directory);
                    Directories.Add(to + directory[from.Length..]);
                }

                return new ContainerCommandResult(0, string.Empty, false);
            }
            case "find":
            {
                var roots = arguments.Skip(1).TakeWhile(argument => argument.StartsWith('/')).ToArray();
                var minDepth = int.Parse(arguments[Array.IndexOf(arguments.ToArray(), "-mindepth") + 1]);
                var format = arguments[^1];
                var output = new System.Text.StringBuilder();
                var exit = 0;
                foreach (var root in roots)
                {
                    if (!Directories.Contains(root))
                    {
                        exit = 1;
                        continue;
                    }

                    if (format == ContainerFileCommands.WorldFormat)
                    {
                        foreach (var file in Files.Where(item => Parent(Parent(item)) == root && item.EndsWith("/level.dat", StringComparison.Ordinal)))
                        {
                            output.Append(Parent(file)).Append("\t1700000000.5\n");
                        }
                    }
                    else if (minDepth == 1 && format == ContainerFileCommands.FileFormat)
                    {
                        foreach (var file in Files.Where(item => Parent(item) == root))
                        {
                            output.Append(root).Append('\t').Append(file[(root.Length + 1)..]).Append("\t42\t1700000000.5\n");
                        }
                    }
                    else
                    {
                        foreach (var entry in Directories.Where(item => Parent(item) == root))
                        {
                            output.Append("d\t").Append(entry[(root.Length + 1)..]).Append('\n');
                        }

                        foreach (var entry in Files.Where(item => Parent(item) == root))
                        {
                            output.Append("f\t").Append(entry[(root.Length + 1)..]).Append('\n');
                        }
                    }
                }

                return new ContainerCommandResult(exit, output.ToString(), false);
            }
            default:
                return new ContainerCommandResult(0, string.Empty, false);
        }
    }

    public Task<string> GetDiagnosticsAsync(ContainerDeployment deployment, int maxBytes, CancellationToken cancellationToken) =>
        Task.FromResult("diagnostics");

    // Container output of the game service (the server log).
    public string LogText { get; set; } = string.Empty;
    public List<(string Service, IReadOnlyList<string> Arguments, string? User, FakeInteractiveProcess Process)> ExecSessions { get; } = [];
    public List<FakeInteractiveProcess> LogFollowers { get; } = [];

    public Task<string> ReadLogsAsync(
        ContainerDeployment deployment,
        string service,
        int tail,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        Calls.Add("logs");
        return Task.FromResult(LogText);
    }

    public Task<IInteractiveProcess> FollowLogsAsync(
        ContainerDeployment deployment,
        string service,
        int tail,
        CancellationToken cancellationToken)
    {
        var process = new FakeInteractiveProcess();
        process.Emit(LogText);
        LogFollowers.Add(process);
        return Task.FromResult<IInteractiveProcess>(process);
    }

    public Task<ITerminalProcess> StartTerminalAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        TerminalSize size,
        CancellationToken cancellationToken,
        bool maintenance = false)
    {
        if (maintenance && !MaintenanceRunning)
        {
            throw new ContainerRuntimeException(ContainerFailureKind.RuntimeUnavailable, "No maintenance container runs.");
        }

        var process = new FakeInteractiveProcess { Respond = input => input + "$ " };
        process.Sizes.Add(size);
        process.Emit("$ ");
        ExecSessions.Add((maintenance ? service + " (maintenance)" : service, arguments, user, process));
        return Task.FromResult<ITerminalProcess>(process);
    }

    public bool MaintenanceRunning { get; set; }
    public List<string> MaintenanceCalls { get; } = [];

    public Task StartMaintenanceAsync(ContainerDeployment deployment, string service, CancellationToken cancellationToken)
    {
        MaintenanceCalls.Add("start " + service);
        MaintenanceRunning = true;
        return Task.CompletedTask;
    }

    public Task StopMaintenanceAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        MaintenanceCalls.Add("stop");
        MaintenanceRunning = false;
        return Task.CompletedTask;
    }

    public Task<bool> IsMaintenanceRunningAsync(ContainerDeployment deployment, CancellationToken cancellationToken) =>
        Task.FromResult(MaintenanceRunning);

    // When set, the service's persistent storage /data is this local folder
    // and file commands (sh scripts) really run on it, with paths mapped.
    public string? LocalStorage { get; set; }
    public List<(IReadOnlyList<string> Arguments, string? User, bool Running)> FileCommands { get; } = [];

    public Task<IReadOnlyList<ContainerVolumeMount>> ListVolumeMountsAsync(
        ContainerDeployment deployment,
        string service,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ContainerVolumeMount>>(
            Deployments.ContainsKey(deployment.ProjectName)
                ? [new ContainerVolumeMount(deployment.ProjectName + "_data", "/data")]
                : []);

    public async Task<ContainerCommandResult> RunAsUserAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        bool running,
        Stream? input,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        FileCommands.Add((arguments, user, running));
        if (OnExec?.Invoke(arguments) is { } scripted)
        {
            return scripted;
        }

        using var process = StartLocal(arguments);
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        if (input is not null)
        {
            await input.CopyToAsync(process.StandardInput.BaseStream, cancellationToken);
        }

        process.StandardInput.Close();
        await process.WaitForExitAsync(cancellationToken);
        return new ContainerCommandResult(process.ExitCode, Unmap(await output), false, Unmap(await error));
    }

    public Task<Stream> OpenOutputStreamAsync(
        ContainerDeployment deployment,
        string service,
        IReadOnlyList<string> arguments,
        string? user,
        bool running,
        CancellationToken cancellationToken)
    {
        FileCommands.Add((arguments, user, running));
        var process = StartLocal(arguments);
        process.StandardInput.Close();
        return Task.FromResult<Stream>(new LocalOutputStream(process));
    }

    private System.Diagnostics.Process StartLocal(IReadOnlyList<string> arguments)
    {
        var storage = LocalStorage ?? throw new InvalidOperationException("No local storage is configured.");
        var info = new System.Diagnostics.ProcessStartInfo(arguments[0])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments.Skip(1))
        {
            info.ArgumentList.Add(argument == "/data" || argument.StartsWith("/data/", StringComparison.Ordinal)
                ? storage + argument["/data".Length..]
                : argument.Replace("\n/data/", "\n" + storage + "/", StringComparison.Ordinal)
                    .Replace("\n/data\n", "\n" + storage + "\n", StringComparison.Ordinal));
        }

        return System.Diagnostics.Process.Start(info)!;
    }

    private string Unmap(string text) =>
        LocalStorage is { } storage ? text.Replace(Path.GetFullPath(storage), "/data", StringComparison.Ordinal) : text;

    private sealed class LocalOutputStream(System.Diagnostics.Process process) : Stream
    {
        private readonly Stream output = process.StandardOutput.BaseStream;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await output.ReadAsync(buffer, cancellationToken);
            if (read == 0 && buffer.Length > 0)
            {
                await process.WaitForExitAsync(cancellationToken);
                if (process.ExitCode != 0)
                {
                    throw new IOException("exit " + process.ExitCode);
                }
            }

            return read;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private bool disposed;

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                if (!process.HasExited)
                {
                    process.Kill(true);
                }

                process.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    public Task RemoveAsync(ContainerDeployment deployment, CancellationToken cancellationToken)
    {
        Calls.Add("remove");
        if (RemoveFailure is not null)
        {
            throw RemoveFailure;
        }

        Deployments.Remove(deployment.ProjectName);
        return Task.CompletedTask;
    }

    private static string Name(ContainerDeploymentRequest request) =>
        $"playvia-{request.Purpose}-{request.OperationId:N}";
}
