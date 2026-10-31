using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Infrastructure.Containers;
using PlayVia.Infrastructure.Storage;
using PlayVia.Infrastructure.Workspaces;

namespace PlayVia.Tests;

public sealed class DockerComposeRuntimeTests : IAsyncLifetime
{
    private const string EffectiveConfig =
        """
        {
          "name": "x",
          "networks": { "default": { "name": "x_default" } },
          "services": {
            "game": {
              "image": "example/game:1",
              "environment": { "PASSWORD_HINT": "pa$word" },
              "ports": [ { "mode": "ingress", "target": 25565, "published": "25565", "protocol": "tcp" } ],
              "restart": "unless-stopped"
            }
          }
        }
        """;

    private readonly string root = Path.Combine(Path.GetTempPath(), "playvia-runtime-" + Guid.NewGuid().ToString("N"));
    private readonly FakeProcessRunner processes = new();
    private IWorkspaceDirectory workspace = null!;
    private Guid operationId;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(root);
        var provider = new LocalWorkspaceProvider(Options.Create(new LocalStorageOptions
        {
            WorkspaceDirectory = Path.Combine(root, "workspaces")
        }));
        operationId = Guid.NewGuid();
        workspace = await provider.CreateAsync(operationId, "validation", default);
        await using var stream = await workspace.CreateAsync("docker-compose.yml", default);
        await stream.WriteAsync("services:\n  game:\n    image: example/game:1\n"u8.ToArray());
        processes.ConfigJson = EffectiveConfig;
    }

    public async Task DisposeAsync()
    {
        await workspace.DisposeAsync();
        Directory.Delete(root, recursive: true);
    }

    private DockerComposeRuntime CreateRuntime(ContainerRuntimeOptions? options = null) =>
        new(
            Options.Create(options ?? FastOptions()),
            processes,
            new DockerEngineClient(Options.Create(options ?? FastOptions())),
            NullLogger<DockerComposeRuntime>.Instance);

    private static ContainerRuntimeOptions FastOptions() => new()
    {
        ProbeInterval = TimeSpan.FromMilliseconds(20),
        CommandTimeout = TimeSpan.FromSeconds(5),
        StartTimeout = TimeSpan.FromSeconds(5)
    };

    private ContainerDeploymentRequest Request(string? probeService = "game", params int[] ports) =>
        new(operationId, "validation", workspace, probeService, ports);

    private static string Ps(string service, string state, string health, string publishers = "[]") =>
        $$"""{"Service":"{{service}}","State":"{{state}}","Health":"{{health}}","Publishers":{{publishers}}}""";

    [Fact]
    public async Task ReportsAClearErrorWhenDockerIsNotInstalled()
    {
        processes.Handler = _ => throw new Win32Exception("No such file or directory");

        var exception = await Assert.ThrowsAsync<ContainerRuntimeException>(
            () => CreateRuntime().StartAsync(Request(), default));

        Assert.Equal(ContainerFailureKind.RuntimeUnavailable, exception.Kind);
        Assert.Contains("not available", exception.Message);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("compose")]
    public async Task ReportsAClearErrorWhenTheDaemonOrComposeAreUnavailable(string failing)
    {
        processes.Handler = command =>
            command.Arguments[0] == failing
                ? new ProcessResult(1, "", "Cannot connect to the Docker daemon at unix:///var/run/docker.sock", false)
                : null;

        var exception = await Assert.ThrowsAsync<ContainerRuntimeException>(
            () => CreateRuntime().StartAsync(Request(), default));

        Assert.Equal(ContainerFailureKind.RuntimeUnavailable, exception.Kind);
        Assert.DoesNotContain("docker.sock", exception.Message);
        Assert.DoesNotContain(processes.Commands, command => command.Arguments.Contains("up"));
    }

    [Fact]
    public async Task StartsAnIsolatedHardenedDeploymentWithAScrubbedEnvironment()
    {
        Environment.SetEnvironmentVariable("PLAYVIA_TEST_SECRET", "top-secret-value");
        try
        {
            var deployment = await CreateRuntime().StartAsync(Request(), default);

            Assert.Equal($"playvia-validation-{operationId:N}", deployment.ProjectName);
            var up = processes.Commands.Single(command => command.Arguments.Contains("up"));
            Assert.Equal("docker", up.FileName);
            Assert.Equal(["compose", "-p", deployment.ProjectName], up.Arguments.Take(3));
            Assert.Contains("--no-build", up.Arguments);

            // Compose runs from the hardened copy in the control folder, never the uploaded file.
            var fileIndex = up.Arguments.ToList().IndexOf("-f");
            var hardenedPath = up.Arguments[fileIndex + 1];
            Assert.EndsWith("compose.hardened.json", hardenedPath);
            Assert.DoesNotContain(Path.Combine("content", "docker-compose.yml"), hardenedPath);
            var hardened = await File.ReadAllTextAsync(hardenedPath);
            Assert.Contains("\"host_ip\":\"127.0.0.1\"", hardened);
            Assert.DoesNotContain("\"published\"", hardened);
            Assert.Contains("\"restart\":\"no\"", hardened);
            Assert.Contains("pa$$word", hardened);
            Assert.Contains($"\"name\":\"{deployment.ProjectName}\"", hardened);

            // Every command: explicit argument list, scrubbed environment, no shell.
            Assert.All(processes.Commands, command =>
            {
                Assert.Equal("docker", command.FileName);
                Assert.DoesNotContain("sh", command.Arguments);
                Assert.DoesNotContain("-c", command.Arguments);
                Assert.DoesNotContain("PLAYVIA_TEST_SECRET", command.Environment.Keys);
                Assert.DoesNotContain(command.Environment.Values, value => value.Contains("top-secret-value"));
                Assert.Subset(
                    new HashSet<string> { "PATH", "HOME", "DOCKER_CONFIG", "DOCKER_HOST", "DOCKER_CONTEXT", "DOCKER_TLS_VERIFY", "DOCKER_CERT_PATH" },
                    command.Environment.Keys.ToHashSet());
                Assert.NotEqual(Environment.GetEnvironmentVariable("HOME"), command.Environment["HOME"]);
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("PLAYVIA_TEST_SECRET", null);
        }
    }

    [Fact]
    public async Task UsesAPerOperationDockerConfigurationWithoutRegistryCredentials()
    {
        var hostConfig = Path.Combine(root, "host-docker");
        Directory.CreateDirectory(Path.Combine(hostConfig, "cli-plugins"));
        await File.WriteAllTextAsync(
            Path.Combine(hostConfig, "config.json"),
            """{ "credsStore": "desktop", "auths": { "registry.example": { "auth": "c2VjcmV0" } }, "currentContext": "custom" }""");
        var previous = Environment.GetEnvironmentVariable("DOCKER_CONFIG");
        Environment.SetEnvironmentVariable("DOCKER_CONFIG", hostConfig);
        try
        {
            await CreateRuntime().StartAsync(Request(), default);
        }
        finally
        {
            Environment.SetEnvironmentVariable("DOCKER_CONFIG", previous);
        }

        var up = processes.Commands.Single(command => command.Arguments.Contains("up"));
        var configDirectory = up.Environment["DOCKER_CONFIG"];
        Assert.NotEqual(hostConfig, configDirectory);
        var written = await File.ReadAllTextAsync(Path.Combine(configDirectory, "config.json"));
        Assert.DoesNotContain("credsStore", written);
        Assert.DoesNotContain("c2VjcmV0", written);
        Assert.Contains("custom", written);
        Assert.True(Directory.Exists(Path.Combine(configDirectory, "cli-plugins")));
    }

    [Fact]
    public async Task InterpolationIsEvaluatedWithAnEmptyEnvFileSoTheApplicationConfigurationCannotLeak()
    {
        await CreateRuntime().StartAsync(Request(), default);

        var config = processes.Commands.Single(command => command.Arguments.Contains("config"));
        var envFile = config.Arguments[config.Arguments.ToList().IndexOf("--env-file") + 1];
        Assert.Equal(string.Empty, await File.ReadAllTextAsync(envFile));
        Assert.Contains("--no-env-resolution", config.Arguments);
    }

    [Fact]
    public async Task RejectsDangerousComposeConfigurationBeforeAnythingIsStarted()
    {
        processes.ConfigJson = """{ "services": { "game": { "image": "x", "privileged": true } } }""";

        var exception = await Assert.ThrowsAsync<ContainerRuntimeException>(
            () => CreateRuntime().StartAsync(Request(), default));

        Assert.Equal(ContainerFailureKind.PolicyViolation, exception.Kind);
        Assert.Contains("privileged", Assert.Single(exception.Issues).Message);
        Assert.DoesNotContain(processes.Commands, command => command.Arguments.Contains("up"));
    }

    [Fact]
    public async Task RejectsExternalFileReferencesBeforeComposeEvenParsesThem()
    {
        await using var stream = await workspace.CreateAsync("docker-compose.yml", default);
        await stream.WriteAsync("include:\n  - /etc/passwd\nservices:\n  game:\n    image: x\n"u8.ToArray());
        await stream.FlushAsync();
        await stream.DisposeAsync();

        var exception = await Assert.ThrowsAsync<ContainerRuntimeException>(
            () => CreateRuntime().StartAsync(Request(), default));

        Assert.Equal(ContainerFailureKind.PolicyViolation, exception.Kind);
        Assert.DoesNotContain(processes.Commands, command => command.Arguments.Contains("config"));
    }

    [Fact]
    public async Task InvalidComposeFilesProduceASafeSingleLineExplanation()
    {
        var contentPath = Path.Combine(Directory.GetDirectories(Path.Combine(root, "workspaces")).Single(), "content");
        processes.ConfigExit = new ProcessResult(
            1, "", $"warning\nservices.game.image must be a string\nvalidating {contentPath}/docker-compose.yml: secret=abc123", false);

        var exception = await Assert.ThrowsAsync<ContainerRuntimeException>(
            () => CreateRuntime().StartAsync(Request(), default));

        Assert.Equal(ContainerFailureKind.PolicyViolation, exception.Kind);
        Assert.DoesNotContain("abc123", exception.Message);
        Assert.DoesNotContain(root, exception.Message);
    }

    [Fact]
    public async Task FailedStartRemovesThePartialDeploymentOfThatProjectOnly()
    {
        processes.UpExit = new ProcessResult(1, "", "Error response from daemon: manifest for example/game:1 not found", false);

        var exception = await Assert.ThrowsAsync<ContainerRuntimeException>(
            () => CreateRuntime().StartAsync(Request(), default));

        Assert.Equal(ContainerFailureKind.StartFailed, exception.Kind);
        Assert.Contains("manifest for example/game:1 not found", exception.Message);
        var down = processes.Commands.Single(command => command.Arguments.Contains("down"));
        Assert.Contains("--volumes", down.Arguments);
        Assert.Contains("--remove-orphans", down.Arguments);
        Assert.Equal($"playvia-validation-{operationId:N}", down.Arguments[down.Arguments.ToList().IndexOf("-p") + 1]);
    }

    [Fact]
    public async Task CancelledStartStillRemovesThePartialDeployment()
    {
        using var cancellation = new CancellationTokenSource();
        processes.OnUp = async token =>
        {
            await cancellation.CancelAsync();
            token.ThrowIfCancellationRequested();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateRuntime().StartAsync(Request(), cancellation.Token));

        Assert.Single(processes.Commands, command => command.Arguments.Contains("down"));
    }

    [Fact]
    public async Task FailedRecreationNeverRemovesTheDeploymentOrItsVolumes()
    {
        processes.UpExit = new ProcessResult(1, "", "image not found", false);

        await Assert.ThrowsAsync<ContainerRuntimeException>(() => CreateRuntime().RecreateAsync(Request(), default));

        var up = processes.Commands.Single(command => command.Arguments.Contains("up"));
        Assert.Contains("--force-recreate", up.Arguments);
        Assert.Contains("--no-start", up.Arguments);
        Assert.DoesNotContain(processes.Commands, command => command.Arguments.Contains("down"));
    }

    [Fact]
    public async Task ContainerCommandsUseFixedArgumentsForTheirProjectAndService()
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);
        processes.Handler = command => command.Arguments.Contains("ps") && command.Arguments.Contains("--quiet")
            ? new ProcessResult(0, "0123456789abcdef\n", "", false)
            : command.Arguments.Contains("volume")
                ? new ProcessResult(0, $"{deployment.ProjectName}_data\nnot a volume!\n", "", false)
                : null;

        await runtime.ExecAsync(deployment, "game", ["rcon-cli", "--", "say hi; rm -rf /"], TimeSpan.FromSeconds(5), default);
        var exec = processes.Commands.Last().Arguments;
        Assert.Equal(["exec", "-T", "game", "rcon-cli", "--", "say hi; rm -rf /"], exec.SkipWhile(argument => argument != "exec"));

        await runtime.RunUtilityAsync(deployment, "game", ["mkdir", "-p", "--", "/data/mods"], TimeSpan.FromSeconds(5), default);
        var run = processes.Commands.Last().Arguments.SkipWhile(argument => argument != "run").ToArray();
        Assert.Equal(["run", "--rm", "--no-deps", "-T", "--pull", "never", "--name"], run[..7]);
        Assert.StartsWith(deployment.ProjectName + "-utility-", run[7]);
        Assert.Equal(["--entrypoint", "mkdir", "game", "-p", "--", "/data/mods"], run[8..]);

        await using (var file = await workspace.CreateAsync("mod.jar", default))
        {
            await file.WriteAsync(new byte[] { 1 });
        }

        await runtime.CopyToServiceAsync(deployment, "game", workspace, "mod.jar", "/data/unloaded_mods/mod.jar", default);
        var copy = processes.Commands.Last().Arguments;
        Assert.Equal("cp", copy[0]);
        Assert.EndsWith("/content/mod.jar", copy[1]);
        Assert.Equal("0123456789abcdef:/data/unloaded_mods/mod.jar", copy[2]);

        Assert.Equal([$"{deployment.ProjectName}_data"], await runtime.ListVolumesAsync(deployment, default));
        Assert.Contains($"label=com.docker.compose.project={deployment.ProjectName}", processes.Commands.Last().Arguments);

        await runtime.KillAsync(deployment, default);
        Assert.Equal("kill", processes.Commands.Last().Arguments[^1]);
        await runtime.StopAsync(deployment, TimeSpan.FromSeconds(90), default);
        Assert.Equal(["stop", "--timeout", "90"], processes.Commands.Last().Arguments.TakeLast(3));
    }

    [Theory]
    [InlineData("game", "../etc/passwd", "/data/x")]
    [InlineData("game", "mod.jar", "/data/../etc")]
    [InlineData("game", "mod.jar", "relative/path")]
    [InlineData("game;rm", "mod.jar", "/data/x")]
    public async Task CopyRejectsPathsOutsideTheWorkspaceOrTheContainerLayout(string service, string source, string target)
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);
        var before = processes.Commands.Count;

        await Assert.ThrowsAsync<ArgumentException>(
            () => runtime.CopyToServiceAsync(deployment, service, workspace, source, target, default));
        Assert.Equal(before, processes.Commands.Count);
    }

    [Fact]
    public async Task RemoveOnlyTouchesTheProjectAndNeverPrunesGlobalResources()
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);

        await runtime.RemoveAsync(deployment, default);

        Assert.DoesNotContain(
            processes.Commands,
            command => command.Arguments.Any(argument => argument is "prune" or "system" or "rmi" or "--all"));
        // The only container removed by name is the project's own maintenance container.
        Assert.All(
            processes.Commands.Where(command => command.Arguments.Contains("rm")),
            command => Assert.Equal(["rm", "--force", $"{deployment.ProjectName}-maintenance"], command.Arguments));
        var down = processes.Commands.Last();
        Assert.Contains("down", down.Arguments);
        Assert.Equal(deployment.ProjectName, down.Arguments[down.Arguments.ToList().IndexOf("-p") + 1]);
    }

    [Fact]
    public async Task ReportsCleanupFailures()
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);
        processes.DownExit = new ProcessResult(1, "", "network has active endpoints", false);

        var exception = await Assert.ThrowsAsync<ContainerRuntimeException>(
            () => runtime.RemoveAsync(deployment, default));

        Assert.Equal(ContainerFailureKind.CleanupFailed, exception.Kind);
    }

    [Fact]
    public async Task ComposeHealthCheckProbeWaitsUntilTheServiceIsHealthy()
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);
        var polls = 0;
        processes.PsProvider = () => ++polls < 3
            ? Ps("game", "running", "starting")
            : Ps("game", "running", "healthy");

        await runtime.WaitUntilReadyAsync(
            deployment,
            new ReadinessProbe(ReadinessProbeKind.ComposeHealthCheck, "game"),
            TimeSpan.FromSeconds(5),
            default);

        Assert.Equal(3, polls);
    }

    [Theory]
    [InlineData("running", "unhealthy", "unhealthy")]
    [InlineData("exited", "", "stopped while starting")]
    [InlineData("running", "", "could not be verified")]
    public async Task ReadinessFailsWithAnExplanationInsteadOfClaimingSuccess(string state, string health, string expected)
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);
        processes.PsProvider = () => Ps("game", state, health);

        var exception = await Assert.ThrowsAsync<ContainerRuntimeException>(() => runtime.WaitUntilReadyAsync(
            deployment,
            new ReadinessProbe(ReadinessProbeKind.ComposeHealthCheck, "game"),
            TimeSpan.FromSeconds(5),
            default));

        // A process that ended is reported as such: waiting longer cannot help.
        Assert.Equal(state == "exited" ? ContainerFailureKind.Exited : ContainerFailureKind.NotReady, exception.Kind);
        Assert.Contains(expected, exception.Message);
    }

    [Fact]
    public async Task ReadinessTimesOut()
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);
        processes.PsProvider = () => Ps("game", "running", "starting");

        var exception = await Assert.ThrowsAsync<ContainerRuntimeException>(() => runtime.WaitUntilReadyAsync(
            deployment,
            new ReadinessProbe(ReadinessProbeKind.ComposeHealthCheck, "game"),
            TimeSpan.FromMilliseconds(200),
            default));

        Assert.Equal(ContainerFailureKind.NotReady, exception.Kind);
        Assert.Contains("did not become ready", exception.Message);
    }

    [Fact]
    public async Task CancellationIsNotReportedAsAFailedProbe()
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);
        processes.PsProvider = () => Ps("game", "running", "starting");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runtime.WaitUntilReadyAsync(
            deployment,
            new ReadinessProbe(ReadinessProbeKind.ComposeHealthCheck, "game"),
            TimeSpan.FromSeconds(30),
            cancellation.Token));
    }

    [Fact]
    public async Task TcpProbeConnectsToTheLoopbackPublishedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var hostPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request("game", 25565), default);
        processes.PsProvider = () => Ps(
            "game", "running", "",
            $$"""[{"URL":"127.0.0.1","TargetPort":25565,"PublishedPort":{{hostPort}},"Protocol":"tcp"}]""");

        await runtime.WaitUntilReadyAsync(
            deployment,
            new ReadinessProbe(ReadinessProbeKind.Tcp, "game", 25565),
            TimeSpan.FromSeconds(5),
            default);

        var ports = Assert.Single((await runtime.InspectAsync(deployment, default)).Services).PublishedLoopbackPorts;
        Assert.Equal(hostPort, ports[25565]);
    }

    [Fact]
    public async Task TcpProbeFailsWhenNothingListens()
    {
        var closed = new TcpListener(IPAddress.Loopback, 0);
        closed.Start();
        var port = ((IPEndPoint)closed.LocalEndpoint).Port;
        closed.Stop();
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request("game", 25565), default);
        processes.PsProvider = () => Ps(
            "game", "running", "",
            $$"""[{"TargetPort":25565,"PublishedPort":{{port}},"Protocol":"tcp"}]""");

        var exception = await Assert.ThrowsAsync<ContainerRuntimeException>(() => runtime.WaitUntilReadyAsync(
            deployment,
            new ReadinessProbe(ReadinessProbeKind.Tcp, "game", 25565),
            TimeSpan.FromMilliseconds(300),
            default));

        Assert.Equal(ContainerFailureKind.NotReady, exception.Kind);
    }

    [Fact]
    public async Task HttpProbeChecksTheExpectedStatus()
    {
        var port = GetFreePort();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                var context = await listener.GetContextAsync();
                context.Response.StatusCode = context.Request.Url!.AbsolutePath == "/health" ? 204 : 500;
                context.Response.Close();
            }
        });
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request("game", 8080), default);
        processes.PsProvider = () => Ps(
            "game", "running", "",
            $$"""[{"TargetPort":8080,"PublishedPort":{{port}},"Protocol":"tcp"}]""");

        await runtime.WaitUntilReadyAsync(
            deployment,
            new ReadinessProbe(ReadinessProbeKind.Http, "game", 8080, "/health", 204),
            TimeSpan.FromSeconds(5),
            default);

        await Assert.ThrowsAsync<ContainerRuntimeException>(() => runtime.WaitUntilReadyAsync(
            deployment,
            new ReadinessProbe(ReadinessProbeKind.Http, "game", 8080, "/health", 200),
            TimeSpan.FromMilliseconds(300),
            default));
        listener.Stop();
    }

    [Fact]
    public async Task UnpublishedProbePortsFailClearly()
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);
        processes.PsProvider = () => Ps("game", "running", "");

        var exception = await Assert.ThrowsAsync<ContainerRuntimeException>(() => runtime.WaitUntilReadyAsync(
            deployment,
            new ReadinessProbe(ReadinessProbeKind.Tcp, "game", 25565),
            TimeSpan.FromSeconds(1),
            default));

        Assert.Contains("is not published", exception.Message);
    }

    [Fact]
    public async Task DiagnosticsAreTruncatedAndStripSecretsAndHostPaths()
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);
        var contentPath = Path.Combine(root, "workspaces");
        processes.LogsOutput =
            $"started in {contentPath}/x/content\nDB_PASSWORD=hunter2 api_key: abcd1234 token=xyz\n" + new string('l', 10_000);

        var diagnostics = await runtime.GetDiagnosticsAsync(deployment, 512, default);

        Assert.True(diagnostics.Length <= 515);
        Assert.DoesNotContain("hunter2", diagnostics);
        var small = await runtime.GetDiagnosticsAsync(deployment, 100_000, default);
        Assert.DoesNotContain("hunter2", small);
        Assert.DoesNotContain("abcd1234", small);
        Assert.DoesNotContain("xyz", small);
        Assert.Contains("<redacted>", small);
    }

    [Fact]
    public async Task RejectsInvalidPurposesAndForeignWorkspaces()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => CreateRuntime().StartAsync(
            new ContainerDeploymentRequest(operationId, "Bad Purpose;", workspace, null, []), default));
        await Assert.ThrowsAsync<ContainerRuntimeException>(() => CreateRuntime().StartAsync(
            new ContainerDeploymentRequest(operationId, "validation", new ForeignWorkspace(), null, []), default));
    }

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [Fact]
    public async Task ACancelledUtilityCommandRemovesItsTemporaryContainer()
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);
        using var cancellation = new CancellationTokenSource();
        processes.Handler = command =>
        {
            if (command.Arguments.Contains("run"))
            {
                // The caller gives up while the utility container runs.
                cancellation.Cancel();
                throw new OperationCanceledException(cancellation.Token);
            }

            return null;
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runtime.RunUtilityAsync(
            deployment, "game", ["find", "/data"], TimeSpan.FromSeconds(5), cancellation.Token));

        var name = processes.Commands.Single(command => command.Arguments.Contains("run")).Arguments
            .SkipWhile(argument => argument != "--name").Skip(1).First();
        var removal = processes.Commands.Last();
        Assert.Equal(["rm", "--force", name], removal.Arguments);
    }

    [Fact]
    public async Task ATimedOutUtilityCommandRemovesItsTemporaryContainerAndReportsTheTimeout()
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);
        processes.Handler = command => command.Arguments.Contains("run")
            ? new ProcessResult(-1, "", "", TimedOut: true)
            : null;

        var result = await runtime.RunUtilityAsync(deployment, "game", ["find", "/data"], TimeSpan.FromSeconds(1), default);

        Assert.True(result.TimedOut);
        Assert.Equal(["rm", "--force"], processes.Commands.Last().Arguments.Take(2));
    }

    [Fact]
    public async Task LogsTerminalsAndFileCommandsUseFixedArgumentsAndValidatedUsers()
    {
        var runtime = CreateRuntime();
        var deployment = await runtime.StartAsync(Request(), default);
        processes.LogsOutput = "[Server thread/INFO]: Done";

        Assert.Equal("[Server thread/INFO]: Done", await runtime.ReadLogsAsync(deployment, "game", 5000, TimeSpan.FromSeconds(5), default));
        Assert.Equal(
            ["logs", "--no-color", "--no-log-prefix", "--tail", "1000", "game"],
            processes.Commands.Last().Arguments.SkipWhile(argument => argument != "logs"));

        await using (await runtime.FollowLogsAsync(deployment, "game", 50, default))
        {
            Assert.Equal(
                ["logs", "--follow", "--no-color", "--no-log-prefix", "--tail", "50", "game"],
                processes.Started.Last().Arguments.SkipWhile(argument => argument != "logs"));
        }

        // File commands: exec in the running container or a named temporary
        // container, always as the given user and with the input attached.
        using var input = new MemoryStream([1, 2, 3]);
        await runtime.RunAsUserAsync(deployment, "game", ["sh", "-c", "cat > \"$1\"", "x", "/data/a"], "1000:1000", true, input, TimeSpan.FromSeconds(5), default);
        Assert.Equal(
            ["exec", "-T", "--user", "1000:1000", "game", "sh", "-c", "cat > \"$1\"", "x", "/data/a"],
            processes.Commands.Last().Arguments.SkipWhile(argument => argument != "exec"));
        Assert.Same(input, processes.Commands.Last().Input);
        await runtime.RunAsUserAsync(deployment, "game", ["sh", "-c", "true"], "1000:1000", false, null, TimeSpan.FromSeconds(5), default);
        var utility = processes.Commands.Last().Arguments.SkipWhile(argument => argument != "run").ToArray();
        Assert.Equal(["run", "--rm", "--no-deps", "-T", "--pull", "never", "--name"], utility[..7]);
        Assert.Equal(["--user", "1000:1000", "--entrypoint", "sh", "game", "-c", "true"], utility[8..]);

        // Terminal and file commands reject options smuggled in as users or services
        // before anything reaches Docker.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            runtime.StartTerminalAsync(deployment, "game", ["/bin/sh"], "--privileged", TerminalSize.Default, default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            runtime.StartTerminalAsync(deployment, "game;rm", ["/bin/sh"], null, TerminalSize.Default, default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            runtime.StartTerminalAsync(deployment, "game", ["/bin/sh"], null, new TerminalSize(0, 0), default));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            runtime.RunAsUserAsync(deployment, "game", ["sh"], "0 --privileged", true, null, TimeSpan.FromSeconds(1), default));
    }

    private sealed class ForeignWorkspace : IWorkspaceDirectory
    {
        public Guid OperationId => Guid.Empty;
        public Task<Stream> OpenReadAsync(string relativePath, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Stream> CreateAsync(string relativePath, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeProcessRunner : IProcessRunner
    {
        public List<ProcessCommand> Commands { get; } = [];
        public Func<ProcessCommand, ProcessResult?>? Handler { get; set; }
        public string ConfigJson { get; set; } = "{}";
        public ProcessResult? ConfigExit { get; set; }
        public ProcessResult? UpExit { get; set; }
        public ProcessResult? DownExit { get; set; }
        public Func<CancellationToken, Task>? OnUp { get; set; }
        public Func<string>? PsProvider { get; set; }
        public string LogsOutput { get; set; } = "";
        public List<ProcessCommand> Started { get; } = [];

        public IInteractiveProcess Start(ProcessCommand command)
        {
            Started.Add(command);
            return new FakeInteractiveProcess();
        }

        public Stream StartReading(ProcessCommand command)
        {
            Started.Add(command);
            return new MemoryStream();
        }

        public async Task<ProcessResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken)
        {
            Commands.Add(command);
            if (Handler?.Invoke(command) is { } custom)
            {
                return custom;
            }

            var args = command.Arguments;
            if (args[0] == "version")
            {
                return new ProcessResult(0, "27.0.0", "", false);
            }

            if (args[0] == "compose" && args.Count == 2 && args[1] == "version")
            {
                return new ProcessResult(0, "v2.30.0", "", false);
            }

            if (args.Contains("config"))
            {
                return ConfigExit ?? new ProcessResult(0, ConfigJson, "", false);
            }

            if (args.Contains("up"))
            {
                if (OnUp is not null)
                {
                    await OnUp(cancellationToken);
                }

                return UpExit ?? new ProcessResult(0, "", "", false);
            }

            if (args.Contains("down"))
            {
                return DownExit ?? new ProcessResult(0, "", "", false);
            }

            if (args.Contains("ps"))
            {
                return new ProcessResult(0, PsProvider?.Invoke() ?? "", "", false);
            }

            if (args.Contains("logs"))
            {
                return new ProcessResult(0, LogsOutput, "", false);
            }

            return new ProcessResult(0, "", "", false);
        }
    }
}
