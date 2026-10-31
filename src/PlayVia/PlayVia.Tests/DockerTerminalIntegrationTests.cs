using System.Text;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Containers;

namespace PlayVia.Tests;

// The container command line against the real Docker daemon: a shell on a
// pseudo-terminal (not a pipe), window resizing, raw control sequences,
// interactive programs that read input after launch, and removal of every
// process of the session when it ends.
public sealed class DockerTerminalIntegrationTests
{
    private const string Compose =
        """
        services:
          game:
            image: busybox:latest
            command: ["sh", "-c", "chown 1000:1000 /data && mkdir -p /www && echo ok > /www/index.html && httpd -f -p 8080 -h /www"]
            environment:
              NAME: "{{playvia.server-name}}"
              PLAYERS: "{{playvia.max-players}}"
            ports:
              - "8080:8080"
            healthcheck:
              test: ["CMD", "wget", "-q", "-O", "-", "http://127.0.0.1:8080/"]
              interval: 1s
              timeout: 2s
              retries: 30
            volumes:
              - data:/data
        volumes:
          data:
        """;

    private const string Monitoring = """{"game":{"type":"fake-game","service":"game","port":8080}}""";

    // Collects the session's output so tests can wait for text to appear.
    private sealed class Screen
    {
        private readonly StringBuilder text = new();
        private readonly List<ServerSessionServerMessage> messages = [];

        public ServerSessionSink Sink => (message, _) =>
        {
            lock (text)
            {
                messages.Add(message);
                text.Append(message.Data);
            }

            return Task.CompletedTask;
        };

        public string Text
        {
            get
            {
                lock (text)
                {
                    return text.ToString();
                }
            }
        }

        public ServerSessionServerMessage? Last
        {
            get
            {
                lock (text)
                {
                    return messages.LastOrDefault();
                }
            }
        }

        public async Task WaitForAsync(string expected, int occurrences = 1)
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (Count(expected) < occurrences)
            {
                if (DateTime.UtcNow > deadline)
                {
                    throw new TimeoutException($"'{expected}' did not appear. Output: {Text}");
                }

                await Task.Delay(50);
            }
        }

        private int Count(string expected)
        {
            var value = Text;
            var count = 0;
            for (var index = value.IndexOf(expected, StringComparison.Ordinal); index >= 0;
                 index = value.IndexOf(expected, index + expected.Length, StringComparison.Ordinal))
            {
                count++;
            }

            return count;
        }
    }

    [DockerFact]
    public async Task TheTerminalIsARealPseudoTerminalThatResizesAndCleansUpItsProcesses()
    {
        await using var host = ServerLifecycleHost.Create(
            services => services.AddSingleton<IContainerRuntime>(provider =>
                ActivatorUtilities.CreateInstance<DockerComposeRuntime>(provider)),
            settings: new Dictionary<string, string?>
            {
                ["ContainerRuntime:ProbeHost"] =
                    Environment.GetEnvironmentVariable("ContainerRuntime__ProbeHost") ?? "127.0.0.1",
                // busybox runs as root by default; the terminal user must still be honored.
                ["ServerSessions:TerminalUser"] = "1000:1000"
            });
        var versionId = await host.PublishVersionAsync(Monitoring, Compose);
        var accepted = await host.CreateServerAsync(versionId);
        var project = $"playvia-server-{accepted.ServerId:N}";
        try
        {
            await host.ExecuteAsync(accepted.OperationId);
            var created = await host.OperationAsync(accepted.OperationId);
            Assert.True(created.Status == ServerOperationStatus.Succeeded, $"{created.ErrorCode}: {created.ErrorMessage}");

            ServerTerminalSession session;
            await using (var scope = host.CreateScope())
            {
                session = await scope.ServiceProvider.GetRequiredService<IServerTerminalService>()
                    .OpenAsync(ServerLifecycleHost.Owner, accepted.ServerId, new TerminalSize(80, 24), default);
            }

            var screen = new Screen();
            await session.AttachAsync(screen.Sink, default);

            // A TTY: the shell reports a terminal device, the initial size and the user.
            await session.WriteAsync("tty; stty size; id -u; echo READY\r", default);
            await screen.WaitForAsync("READY\r\n");
            Assert.Contains("/dev/pts/", screen.Text);
            Assert.Contains("24 80", screen.Text);
            Assert.Contains("1000", screen.Text);

            // Resizing reaches the program in the terminal.
            await session.ResizeAsync(new TerminalSize(120, 40), default);
            await session.WriteAsync("stty size; echo RESIZED\r", default);
            await screen.WaitForAsync("RESIZED\r\n");
            Assert.Contains("40 120", screen.Text);

            // Control sequences pass through unchanged for the terminal emulator.
            await session.WriteAsync("printf '\\033[2J\\033[HCLEARED\\n'\r", default);
            await screen.WaitForAsync("CLEARED");
            Assert.Contains("\u001b[2J\u001b[H", screen.Text);

            // An interactive program reads input after it started.
            await session.WriteAsync("read -p 'Name? ' name; echo \"Hello $name\"\r", default);
            await screen.WaitForAsync("Name? ");
            await session.WriteAsync("Steve\r", default);
            await screen.WaitForAsync("Hello Steve");

            // Ctrl+C reaches the foreground program as a signal (a pipe could not do this).
            await session.WriteAsync("sleep 600\r", default);
            await Task.Delay(500);
            await session.WriteAsync("\u0003", default);
            await session.WriteAsync("echo INTERRUPTED\r", default);
            await screen.WaitForAsync("INTERRUPTED\r\n");

            // A background job survives a disconnect of Docker's attach, so
            // ending the session must remove it explicitly.
            await session.WriteAsync("sleep 7777 & echo STARTED\r", default);
            await screen.WaitForAsync("STARTED\r\n");
            Assert.True(ProcessRuns(project, "sleep 7777"));

            await session.TerminateAsync();
            await session.Completion.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal("terminated", screen.Last?.Code);
            Assert.False(ProcessRuns(project, "sleep 7777"));
            Assert.False(ProcessRuns(project, "sh -i"));
        }
        finally
        {
            DockerFactAttribute.Run("compose", "-p", project, "down", "--volumes", "--remove-orphans");
        }
    }

    [DockerFact]
    public async Task AShellThatExitsEndsTheSessionWithItsExitCode()
    {
        await using var host = ServerLifecycleHost.Create(
            services => services.AddSingleton<IContainerRuntime>(provider =>
                ActivatorUtilities.CreateInstance<DockerComposeRuntime>(provider)),
            settings: new Dictionary<string, string?>
            {
                ["ContainerRuntime:ProbeHost"] =
                    Environment.GetEnvironmentVariable("ContainerRuntime__ProbeHost") ?? "127.0.0.1"
            });
        var versionId = await host.PublishVersionAsync(Monitoring, Compose);
        var accepted = await host.CreateServerAsync(versionId);
        var project = $"playvia-server-{accepted.ServerId:N}";
        try
        {
            await host.ExecuteAsync(accepted.OperationId);
            ServerTerminalSession session;
            await using (var scope = host.CreateScope())
            {
                session = await scope.ServiceProvider.GetRequiredService<IServerTerminalService>()
                    .OpenAsync(ServerLifecycleHost.Owner, accepted.ServerId, TerminalSize.Default, default);
            }

            var screen = new Screen();
            await session.AttachAsync(screen.Sink, default);
            await session.WriteAsync("exit 3\r", default);
            await session.Completion.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal("exited", screen.Last?.Code);
            Assert.Equal(3, screen.Last?.ExitCode);
        }
        finally
        {
            DockerFactAttribute.Run("compose", "-p", project, "down", "--volumes", "--remove-orphans");
        }
    }

    private static bool ProcessRuns(string project, string command) =>
        DockerFactAttribute.Run("exec", $"{project}-game-1", "sh", "-c",
            $"ps -o args | grep -v grep | grep -qF '{command}'");

    [DockerFact]
    public async Task TheFileManagerStaysInsideTheVolumeAndKeepsDataAcrossRecreation()
    {
        await using var host = ServerLifecycleHost.Create(
            services => services.AddSingleton<IContainerRuntime>(provider =>
                ActivatorUtilities.CreateInstance<DockerComposeRuntime>(provider)),
            settings: new Dictionary<string, string?>
            {
                ["ContainerRuntime:ProbeHost"] =
                    Environment.GetEnvironmentVariable("ContainerRuntime__ProbeHost") ?? "127.0.0.1"
            });
        var versionId = await host.PublishVersionAsync(Monitoring, Compose);
        var accepted = await host.CreateServerAsync(versionId);
        var project = $"playvia-server-{accepted.ServerId:N}";
        var owner = ServerLifecycleHost.Owner;
        async Task<T> FilesAsync<T>(Func<IServerFileService, Task<T>> action)
        {
            await using var scope = host.CreateScope();
            return await action(scope.ServiceProvider.GetRequiredService<IServerFileService>());
        }

        try
        {
            await host.ExecuteAsync(accepted.OperationId);
            Assert.Equal(ServerOperationStatus.Succeeded, (await host.OperationAsync(accepted.OperationId)).Status);

            // Only the server's named volume is a root (BusyBox: the stat fallback is used).
            var listing = await FilesAsync(service => service.ListAsync(owner, accepted.ServerId, null, null, default));
            var root = Assert.Single(listing.Roots);
            Assert.Equal("/data", root.ContainerPath);
            Assert.Empty(listing.Entries);

            var bytes = Encoding.UTF8.GetBytes("hello from PlayVia\n");
            using (var upload = new MemoryStream(bytes))
            {
                await FilesAsync(service => service.UploadAsync(owner, accepted.ServerId, root.Id, "", "hello.txt", upload, bytes.Length, false, default));
            }

            await FilesAsync(service => service.CreateDirectoryAsync(owner, accepted.ServerId, new ServerFilePathRequest(root.Id, "world"), default));
            await FilesAsync(service => service.MoveAsync(owner, accepted.ServerId, new MoveServerFileRequest(root.Id, "hello.txt", "world/hello.txt"), default));
            var text = await FilesAsync(service => service.ReadTextAsync(owner, accepted.ServerId, root.Id, "world/hello.txt", default));
            Assert.Equal("hello from PlayVia\n", text.Content);
            var world = await FilesAsync(service => service.ListAsync(owner, accepted.ServerId, root.Id, "world", default));
            var hello = Assert.Single(world.Entries);
            Assert.Equal(bytes.Length, hello.SizeBytes);

            // Symbolic links planted in the volume cannot lead to the rest of the container.
            Assert.True(DockerFactAttribute.Run("exec", $"{project}-game-1", "ln", "-s", "/etc", "/data/escape"));
            Assert.True(DockerFactAttribute.Run("exec", $"{project}-game-1", "ln", "-s", "/etc/passwd", "/data/passwd"));
            var escape = await Assert.ThrowsAsync<Application.Exceptions.ServerRequestException>(() =>
                FilesAsync(service => service.ListAsync(owner, accepted.ServerId, root.Id, "escape", default)));
            Assert.Equal("file_outside", escape.ErrorCode);
            var passwd = await Assert.ThrowsAsync<Application.Exceptions.ServerRequestException>(() =>
                FilesAsync(service => service.ReadTextAsync(owner, accepted.ServerId, root.Id, "passwd", default)));
            Assert.Equal("file_not_a_file", passwd.ErrorCode);

            // A stopped server is managed through a temporary container with the same volume.
            var stop = await host.RequestAsync(accepted.ServerId, ServerOperationType.Stop);
            await host.ExecuteAsync(stop.OperationId);
            var stopped = await FilesAsync(service => service.ListAsync(owner, accepted.ServerId, root.Id, "world", default));
            Assert.False(stopped.ServerRunning);
            Assert.Equal("hello.txt", Assert.Single(stopped.Entries).Name);

            // Recreating the container (as a configuration change does) reattaches the same volume.
            await using (var scope = host.CreateScope())
            {
                var runtime = scope.ServiceProvider.GetRequiredService<IContainerRuntime>();
                var workspaces = scope.ServiceProvider.GetRequiredService<IServerWorkspaceStore>();
                await using var workspace = (await workspaces.OpenAsync(accepted.ServerId, default))!;
                var request = new Application.Dtos.VersionUploads.ContainerDeploymentRequest(
                    accepted.ServerId, Application.Dtos.VersionUploads.PackageConventions.ServerPurpose, workspace, "game", [8080]);
                var before = await runtime.ListVolumesAsync(await runtime.AttachAsync(request, default), default);
                var recreated = await runtime.RecreateAsync(request, default);
                Assert.Equal(before, await runtime.ListVolumesAsync(recreated, default));
            }

            var kept = await FilesAsync(service => service.ReadTextAsync(owner, accepted.ServerId, root.Id, "world/hello.txt", default));
            Assert.Equal("hello from PlayVia\n", kept.Content);
        }
        finally
        {
            DockerFactAttribute.Run("compose", "-p", project, "down", "--volumes", "--remove-orphans");
        }
    }

    private static string Docker(params string[] arguments)
    {
        var info = new System.Diagnostics.ProcessStartInfo("docker") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = System.Diagnostics.Process.Start(info)!;
        var output = process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? output.Trim() : string.Empty;
    }

    [DockerFact]
    public async Task MaintenanceModeRunsTheContainerWithoutTheGameAndEndsWithStartOrDelete()
    {
        await using var host = ServerLifecycleHost.Create(
            services => services.AddSingleton<IContainerRuntime>(provider =>
                ActivatorUtilities.CreateInstance<DockerComposeRuntime>(provider)),
            settings: new Dictionary<string, string?>
            {
                ["ContainerRuntime:ProbeHost"] =
                    Environment.GetEnvironmentVariable("ContainerRuntime__ProbeHost") ?? "127.0.0.1",
                ["ServerSessions:TerminalUser"] = "1000:1000"
            });
        var owner = ServerLifecycleHost.Owner;
        var versionId = await host.PublishVersionAsync(Monitoring, Compose);
        var accepted = await host.CreateServerAsync(versionId);
        var project = $"playvia-server-{accepted.ServerId:N}";
        var maintenance = $"{project}-maintenance";
        async Task RunAsync(Task<ServerOperationAcceptedDto> request)
        {
            var operation = await request;
            await host.ExecuteAsync(operation.OperationId);
            var result = await host.OperationAsync(operation.OperationId);
            Assert.True(result.Status == ServerOperationStatus.Succeeded, $"{result.ErrorCode}: {result.ErrorMessage}");
        }

        async Task<ServerOperationAcceptedDto> MaintenanceAsync(ServerOperationType type)
        {
            await using var scope = host.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IServerManagementService>()
                .RequestMaintenanceAsync(owner, accepted.ServerId, type, null, default);
        }

        try
        {
            await RunAsync(Task.FromResult(accepted));
            await RunAsync(host.RequestAsync(accepted.ServerId, ServerOperationType.Stop));
            await RunAsync(MaintenanceAsync(ServerOperationType.StartMaintenance));

            Assert.Equal("true", Docker("inspect", "--format", "{{.State.Running}}", maintenance));
            // No game ports are published.
            Assert.Equal(string.Empty, Docker("port", maintenance));

            ServerTerminalSession session;
            await using (var scope = host.CreateScope())
            {
                session = await scope.ServiceProvider.GetRequiredService<IServerTerminalService>()
                    .OpenAsync(owner, accepted.ServerId, new TerminalSize(80, 24), default);
            }

            var screen = new Screen();
            await session.AttachAsync(screen.Sink, default);
            // The server's storage is there; the game (httpd) is not.
            await session.WriteAsync("touch /data/repaired; ps -o comm | grep -q '^httpd$' && echo GAME || echo NO-GAME\r", default);
            await screen.WaitForAsync("\r\nNO-GAME\r\n");
            await session.TerminateAsync();

            // Starting the server ends maintenance mode and keeps what was changed in it.
            await RunAsync(host.RequestAsync(accepted.ServerId, ServerOperationType.Start));
            Assert.Equal(string.Empty, Docker("ps", "--all", "--quiet", "--filter", $"name=^{maintenance}$"));
            Assert.Contains("repaired", Docker("compose", "-p", project, "exec", "-T", "game", "ls", "/data"));

            // Deleting a server in maintenance mode removes the maintenance container and the volumes.
            await RunAsync(host.RequestAsync(accepted.ServerId, ServerOperationType.Stop));
            await RunAsync(MaintenanceAsync(ServerOperationType.StartMaintenance));
            await RunAsync(host.RequestAsync(accepted.ServerId, ServerOperationType.Delete));
            Assert.Equal(string.Empty, Docker("ps", "--all", "--quiet", "--filter", $"name=^{maintenance}$"));
            Assert.Equal(string.Empty, Docker("volume", "ls", "--quiet", "--filter", $"label=com.docker.compose.project={project}"));
        }
        finally
        {
            DockerFactAttribute.Run("rm", "--force", maintenance);
            DockerFactAttribute.Run("compose", "-p", project, "down", "--volumes", "--remove-orphans");
        }
    }
}
