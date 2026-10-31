using System.Text;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;
using PlayVia.Application.Services.Adapters;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Containers;
using PlayVia.Infrastructure.Services;

namespace PlayVia.Tests;

// Runs only with PLAYVIA_RUN_MINECRAFT_TESTS=1: it downloads and starts a real
// Paper server, which takes several minutes.
public sealed class MinecraftDockerFactAttribute : DockerFactAttribute
{
    public MinecraftDockerFactAttribute()
    {
        if (Skip is null && Environment.GetEnvironmentVariable("PLAYVIA_RUN_MINECRAFT_TESTS") != "1")
        {
            Skip = "Set PLAYVIA_RUN_MINECRAFT_TESTS=1 to run the Minecraft integration test.";
        }
    }
}

// The development Paper sample on the real itzg/minecraft-server image:
// loaded chunks and entities over RCON, a full-screen program in the
// terminal, the file manager, a MOTD change confirmed by Server List Ping,
// and the warned (cancelled) and immediate graceful restarts.
public sealed class DockerMinecraftIntegrationTests
{
    private static readonly Guid Owner = ServerLifecycleHost.Owner;

    private static async Task<T> UseAsync<TService, T>(ServerLifecycleHost host, Func<TService, Task<T>> action)
        where TService : notnull
    {
        await using var scope = host.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private static async Task<T> EventuallyAsync<T>(Func<Task<T>> read, Func<T, bool> done, TimeSpan timeout, string what)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var value = await read();
            if (done(value))
            {
                return value;
            }

            Assert.True(DateTime.UtcNow < deadline, $"{what} did not happen in time. Last value: {value}");
            await Task.Delay(1000);
        }
    }

    [MinecraftDockerFact]
    public async Task ThePaperSampleProvidesRealMetricsTerminalFilesMotdAndRestarts()
    {
        await using var host = ServerLifecycleHost.Create(
            services => services.AddSingleton<IContainerRuntime>(provider =>
                ActivatorUtilities.CreateInstance<DockerComposeRuntime>(provider)),
            settings: new Dictionary<string, string?>
            {
                ["ContainerRuntime:ProbeHost"] =
                    Environment.GetEnvironmentVariable("ContainerRuntime__ProbeHost") ?? "127.0.0.1",
                ["ServerLifecycle:ShutdownWarningDuration"] = "00:00:20"
            });
        string compose;
        using (var archive = System.IO.Compression.ZipFile.OpenRead(
                   Path.Combine(AppContext.BaseDirectory, "Assets", DevelopmentSampleDataSeeder.PaperArchiveFileName)))
        using (var reader = new StreamReader(archive.GetEntry("docker-compose.yml")!.Open()))
        {
            compose = await reader.ReadToEndAsync();
        }

        var versionId = await host.PublishVersionAsync(
            DevelopmentSampleDataSeeder.SampleMonitoringConfiguration, compose,
            adapter: DevelopmentSampleDataSeeder.PaperAdapterConfiguration,
            probe: new Application.Dtos.VersionUploads.ReadinessProbe(
                Application.Dtos.VersionUploads.ReadinessProbeKind.ComposeHealthCheck, "minecraft",
                Timeout: TimeSpan.FromMinutes(5)));
        var accepted = await host.CreateServerAsync(versionId);
        var serverId = accepted.ServerId;
        var project = $"playvia-server-{serverId:N}";
        try
        {
            await host.ExecuteAsync(accepted.OperationId);
            var created = await host.OperationAsync(accepted.OperationId);
            Assert.True(created.Status == ServerOperationStatus.Succeeded, $"{created.ErrorCode}: {created.ErrorMessage}");

            // 1. Loaded chunks and entities are real measurements: forcing chunks to load raises them.
            Task<ServerLiveStatisticsDto> StatisticsAsync() =>
                UseAsync<IServerManagementService, ServerLiveStatisticsDto>(host, service => service.GetStatisticsAsync(Owner, serverId, default));
            double? Value(ServerLiveStatisticsDto statistics, string key) =>
                statistics.Statistics.Single(item => item.Feature.Key == key) is { State: MetricState.Available } item ? item.Value : null;
            var before = await EventuallyAsync(StatisticsAsync,
                statistics => Value(statistics, FeatureKeys.LoadedChunks) is not null && Value(statistics, FeatureKeys.LoadedEntities) is not null,
                TimeSpan.FromMinutes(2), "Reading loaded chunks and entities");
            await UseAsync<IServerManagementService, ConsoleCommandResultDto>(host, service =>
                service.ExecuteCommandAsync(Owner, serverId, new ConsoleCommandRequest("forceload add 0 0 47 47"), default));
            var after = await EventuallyAsync(StatisticsAsync,
                statistics => Value(statistics, FeatureKeys.LoadedChunks) >= Value(before, FeatureKeys.LoadedChunks) + 9,
                TimeSpan.FromMinutes(1), "Loading 9 more chunks");
            Assert.True(Value(after, FeatureKeys.LoadedEntities) >= 0);

            // 2. A full-screen program (nano) runs in the terminal and edits a file.
            ServerTerminalSession terminal;
            await using (var scope = host.CreateScope())
            {
                terminal = await scope.ServiceProvider.GetRequiredService<IServerTerminalService>()
                    .OpenAsync(Owner, serverId, new TerminalSize(100, 30), default);
            }

            var screen = new StringBuilder();
            await terminal.AttachAsync((message, _) =>
            {
                lock (screen)
                {
                    screen.Append(message.Data);
                }

                return Task.CompletedTask;
            }, default);
            string Screen()
            {
                lock (screen)
                {
                    return screen.ToString();
                }
            }

            await terminal.WriteAsync("nano /data/playvia-note.txt\r", default);
            await EventuallyAsync(() => Task.FromResult(Screen()), text => text.Contains("GNU nano"), TimeSpan.FromSeconds(20), "nano starting");
            await terminal.WriteAsync("Written in nano through PlayVia", default);
            await terminal.WriteAsync("\u000f", default);   // Ctrl+O: write out
            await EventuallyAsync(() => Task.FromResult(Screen()), text => text.Contains("File Name to Write"), TimeSpan.FromSeconds(10), "the save prompt");
            await terminal.WriteAsync("\r", default);
            await EventuallyAsync(() => Task.FromResult(Screen()), text => text.Contains("Wrote 1 line"), TimeSpan.FromSeconds(10), "saving");
            await terminal.WriteAsync("\u0018", default);   // Ctrl+X: exit
            // nano leaves the alternate screen; then the shell prompts again.
            await EventuallyAsync(() => Task.FromResult(Screen()), text => text.Contains("\u001b[?1049l"), TimeSpan.FromSeconds(10), "nano exiting");
            await Task.Delay(500);
            await terminal.WriteAsync("cat /data/playvia-note.txt; echo NANO-DONE\r", default);
            await EventuallyAsync(() => Task.FromResult(Screen()), text => text.Contains("NANO-DONE\r\n"), TimeSpan.FromSeconds(10), "leaving nano");
            Assert.Contains("Written in nano through PlayVia", Screen());
            await terminal.TerminateAsync();

            // 3. The file manager sees the file; the RCON credentials stay hidden.
            var listing = await UseAsync<IServerFileService, ServerFilesDto>(host, service => service.ListAsync(Owner, serverId, null, null, default));
            Assert.Contains(listing.Entries, entry => entry.Name == "playvia-note.txt");
            var properties = await UseAsync<IServerFileService, ServerTextFileDto>(host, service =>
                service.ReadTextAsync(Owner, serverId, listing.Root!, "server.properties", default));
            Assert.True(properties.Redacted);
            Assert.Contains("rcon.password=********", properties.Content);

            // 4. The MOTD changes through server.properties and an immediate graceful restart.
            var motd = await UseAsync<IServerMotdService, ServerMotdDto>(host, service => service.GetAsync(Owner, serverId, default));
            Assert.Equal(FeatureAvailability.Available, motd.Feature.Availability);
            // The configured value (server.properties) is what the running server shows.
            Assert.NotNull(motd.Configured);
            Assert.Equal(motd.Configured, motd.Live);
            Assert.False(motd.RestartPending);
            var change = await UseAsync<IServerMotdService, ServerOperationAcceptedDto>(host, service =>
                service.UpdateAsync(Owner, serverId, new UpdateMotdRequest("§aVerified by §lPlayVia"), default));
            await host.ExecuteAsync(change.OperationId);
            var changed = await host.OperationAsync(change.OperationId);
            Assert.True(changed.Status == ServerOperationStatus.Succeeded, $"{changed.ErrorCode}: {changed.ErrorMessage}");
            Assert.Contains("\"verifiedLive\":true", changed.ResultJson);
            Assert.Empty(ServerOperationResult.Notes(changed.ResultJson));
            var live = await UseAsync<IServerMotdService, ServerMotdDto>(host, service => service.GetAsync(Owner, serverId, default));
            Assert.Equal("Verified by PlayVia", live.Live);
            Assert.False(live.RestartPending);

            // 5. A warned restart is scheduled by the backend, announced in game, and cancelled.
            var warned = await UseAsync<IServerManagementService, ServerOperationAcceptedDto>(host, service =>
                service.RequestShutdownAsync(Owner, serverId, ServerOperationType.Restart,
                    new ServerShutdownRequest(WarnPlayers: true, WarningMessage: "Maintenance window"), default));
            var countdown = host.ExecuteAsync(warned.OperationId);
            await EventuallyAsync(() => host.OperationAsync(warned.OperationId), operation => operation.ScheduledFor is not null,
                TimeSpan.FromSeconds(20), "Scheduling the restart");
            var log = await EventuallyAsync(
                () => UseAsync<IServerAdministrationService, ServerLogDto>(host, service => service.GetLogAsync(Owner, serverId, 50, default)),
                result => string.Join('\n', result.Lines).Contains("The server will restart in 20 seconds. Maintenance window"),
                TimeSpan.FromSeconds(20), "The first warning");
            Assert.NotNull(log);
            await UseAsync<IServerManagementService, bool>(host, async service =>
            {
                await service.CancelOperationAsync(Owner, serverId, warned.OperationId, default);
                return true;
            });
            await countdown.WaitAsync(TimeSpan.FromMinutes(1));
            Assert.Equal(ServerOperationStatus.Cancelled, (await host.OperationAsync(warned.OperationId)).Status);
            Assert.Equal(ServerRuntimeState.Running, (await host.InstanceAsync(serverId)).RuntimeState);

            // 6. An immediate graceful restart saves and stops in time (no forced stop) and keeps the data.
            var restart = await UseAsync<IServerManagementService, ServerOperationAcceptedDto>(host, service =>
                service.RequestShutdownAsync(Owner, serverId, ServerOperationType.Restart, new ServerShutdownRequest(), default));
            await host.ExecuteAsync(restart.OperationId);
            var restarted = await host.OperationAsync(restart.OperationId);
            Assert.True(restarted.Status == ServerOperationStatus.Succeeded, $"{restarted.ErrorCode}: {restarted.ErrorMessage}");
            Assert.Empty(ServerOperationResult.Notes(restarted.ResultJson));
            var note = await UseAsync<IServerFileService, ServerTextFileDto>(host, service =>
                service.ReadTextAsync(Owner, serverId, listing.Root!, "playvia-note.txt", default));
            Assert.Contains("Written in nano through PlayVia", note.Content);
        }
        finally
        {
            DockerFactAttribute.Run("compose", "-p", project, "down", "--volumes", "--remove-orphans");
        }
    }
}
