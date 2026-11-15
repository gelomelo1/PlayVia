using System.Diagnostics;
using System.IO.Compression;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Mappings;
using PlayVia.Application.Services;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Containers;
using PlayVia.Infrastructure.Services;

namespace PlayVia.Tests;

// The development Fabric sample on the real image with a mod whose required
// mod (fabric-api) is missing: the upload names the requirement, activation
// fails within seconds with Fabric's own explanation instead of a 10-minute
// timeout, and the owner recovers through maintenance mode, deactivation and
// deletion of the staged mod. Opt-in like DockerMinecraftIntegrationTests.
public sealed class DockerFabricRecoveryIntegrationTests
{
    private static readonly Guid Owner = ServerLifecycleHost.Owner;

    private static async Task<T> UseAsync<TService, T>(ServerLifecycleHost host, Func<TService, Task<T>> action)
        where TService : notnull
    {
        await using var scope = host.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private static MemoryStream ModArchive()
    {
        var jar = new MemoryStream();
        using (var archive = new ZipArchive(jar, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(archive.CreateEntry("fabric.mod.json").Open()))
        {
            writer.Write("""
                {"schemaVersion":1,"id":"needsapi","version":"1.0.0","name":"Needs API",
                 "depends":{"fabricloader":"*","minecraft":"*","fabric-api":"*"}}
                """);
        }

        var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        using (var entry = archive.CreateEntry("needsapi.jar").Open())
        {
            jar.Position = 0;
            jar.CopyTo(entry);
        }

        zip.Position = 0;
        return zip;
    }

    [MinecraftDockerFact]
    public async Task AModWithAMissingRequirementFailsFastAndTheServerCanBeRepaired()
    {
        await using var host = ServerLifecycleHost.Create(
            services => services.AddSingleton<IContainerRuntime>(provider =>
                ActivatorUtilities.CreateInstance<DockerComposeRuntime>(provider)),
            settings: new Dictionary<string, string?>
            {
                ["ContainerRuntime:ProbeHost"] =
                    Environment.GetEnvironmentVariable("ContainerRuntime__ProbeHost") ?? "127.0.0.1"
            });
        string compose;
        using (var archive = ZipFile.OpenRead(
                   Path.Combine(AppContext.BaseDirectory, "Assets", DevelopmentSampleDataSeeder.FabricArchiveFileName)))
        using (var reader = new StreamReader(archive.GetEntry("docker-compose.yml")!.Open()))
        {
            compose = await reader.ReadToEndAsync();
        }

        var versionId = await host.PublishVersionAsync(
            DevelopmentSampleDataSeeder.SampleMonitoringConfiguration, compose,
            adapter: DevelopmentSampleDataSeeder.FabricAdapterConfiguration,
            probe: new Application.Dtos.VersionUploads.ReadinessProbe(
                Application.Dtos.VersionUploads.ReadinessProbeKind.ComposeHealthCheck, "minecraft",
                Timeout: TimeSpan.FromMinutes(5)));
        var accepted = await host.CreateServerAsync(versionId);
        var serverId = accepted.ServerId;
        var project = $"playvia-server-{serverId:N}";
        try
        {
            async Task<ServerOperation> RunAsync(ServerOperationAcceptedDto operation)
            {
                await host.ExecuteAsync(operation.OperationId);
                return await host.OperationAsync(operation.OperationId);
            }

            Assert.Equal(ServerOperationStatus.Succeeded, (await RunAsync(accepted)).Status);

            var upload = await UseAsync<IServerContentService, ContentUploadAcceptedDto>(host, service =>
                service.UploadModsAsync(Owner, serverId, ModArchive(), default));
            Assert.Contains(upload.Notes, note => note.StartsWith("needsapi.jar requires fabric-api.", StringComparison.Ordinal));
            Assert.Equal(ServerOperationStatus.Succeeded, (await RunAsync(upload.Operation)).Status);

            // Activation restarts the server, Fabric refuses to load, and the
            // failure arrives within seconds with Fabric's explanation.
            var watch = Stopwatch.StartNew();
            var failed = await RunAsync(await UseAsync<IServerContentService, ServerOperationAcceptedDto>(host, service =>
                service.ChangeModAsync(Owner, serverId, true, new ModChangeRequest("needsapi.jar", new BackupDecision(false, true)), default)));
            Assert.True(failed.ErrorCode == "server_exited", $"{failed.ErrorCode}: {failed.ErrorMessage} {failed.IssuesJson}");
            Assert.True(watch.Elapsed < TimeSpan.FromMinutes(3), $"Took {watch.Elapsed}.");
            var log = MyServersMappings.ToProgress(new ServerOperationEntry(
                failed.Id, failed.Type, failed.Status, failed.Stage, failed.StageCode, failed.StatusMessage, failed.ErrorCode,
                failed.ErrorMessage, failed.IssuesJson, failed.CreatedAt, failed.StartedAt, failed.UpdatedAt, failed.CompletedAt))
                .Issues.Where(issue => issue.Code == "server_log").Select(issue => issue.Message).ToArray();
            Assert.Contains(log, line => line.Contains("fabric-api", StringComparison.Ordinal));

            // Maintenance mode: the container runs without the game, and the terminal works.
            Assert.Equal(ServerOperationStatus.Succeeded, (await RunAsync(await UseAsync<IServerManagementService, ServerOperationAcceptedDto>(host, service =>
                service.RequestMaintenanceAsync(Owner, serverId, ServerOperationType.StartMaintenance, null, default)))).Status);
            ServerTerminalSession terminal;
            await using (var scope = host.CreateScope())
            {
                terminal = await scope.ServiceProvider.GetRequiredService<IServerTerminalService>()
                    .OpenAsync(Owner, serverId, new TerminalSize(100, 30), default);
            }

            var screen = new System.Text.StringBuilder();
            await terminal.AttachAsync((message, _) =>
            {
                lock (screen)
                {
                    screen.Append(message.Data);
                }

                return Task.CompletedTask;
            }, default);
            await terminal.WriteAsync("ls /data/mods; echo LISTED\r", default);
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (true)
            {
                string text;
                lock (screen)
                {
                    text = screen.ToString();
                }

                if (text.Contains("LISTED\r\n", StringComparison.Ordinal))
                {
                    Assert.Contains("needsapi.jar", text);
                    break;
                }

                Assert.True(DateTime.UtcNow < deadline, $"The terminal did not answer: {text}");
                await Task.Delay(200);
            }

            await terminal.TerminateAsync();

            // Deactivating the mod repairs the server; starting it ends maintenance mode.
            Assert.Equal(ServerOperationStatus.Succeeded, (await RunAsync(await UseAsync<IServerContentService, ServerOperationAcceptedDto>(host, service =>
                service.ChangeModAsync(Owner, serverId, false, new ModChangeRequest("needsapi.jar", new BackupDecision(false, true)), default)))).Status);
            var started = await RunAsync(await UseAsync<IServerLifecycleService, ServerOperationAcceptedDto>(host, service =>
                service.RequestOperationAsync(Owner, serverId, ServerOperationType.Start, null, default)));
            Assert.True(started.Status == ServerOperationStatus.Succeeded, $"{started.ErrorCode}: {started.ErrorMessage}");
            Assert.Null((await host.InstanceAsync(serverId)).MaintenanceSince);

            // The staged mod can be deleted while the server runs.
            Assert.Equal(ServerOperationStatus.Succeeded, (await RunAsync(await UseAsync<IServerContentService, ServerOperationAcceptedDto>(host, service =>
                service.DeleteStagedAsync(Owner, serverId, ServerOperationType.ManageMods,
                    new StagedContentDeletionRequest("needsapi.jar", true), default)))).Status);
            var mods = await UseAsync<IServerContentService, ServerModsDto>(host, service => service.GetModsAsync(Owner, serverId, default));
            Assert.Empty(mods.Staged);
            Assert.Empty(mods.Active);
            Assert.Equal(ServerRuntimeState.Running, (await host.InstanceAsync(serverId)).RuntimeState);
        }
        finally
        {
            DockerFactAttribute.Run("rm", "--force", $"{project}-maintenance");
            DockerFactAttribute.Run("compose", "-p", project, "down", "--volumes", "--remove-orphans");
        }
    }
}
