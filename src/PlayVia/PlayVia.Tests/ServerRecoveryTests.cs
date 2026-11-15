using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using static PlayVia.Tests.ServerManagementTests;

namespace PlayVia.Tests;

// Getting a server out of trouble: a game that stops while it starts is
// reported at once with the end of its log, staged mods and worlds can be
// deleted, and maintenance mode runs the container without the game for the
// terminal.
public sealed class ServerRecoveryTests
{
    private static readonly Guid Owner = ServerLifecycleHost.Owner;
    private static readonly BackupDecision WithoutBackup = new(false, true);
    private static readonly string[] FabricFeatures = [.. VanillaFeatures, "mod-management"];

    // The end of a real Fabric log when a mod's dependency is missing.
    private const string FabricLog =
        "[init] Starting the Minecraft server...\n" +
        "[16:33:43] [main/INFO]: Loading Minecraft 26.3 with Fabric Loader 0.20.1\n" +
        "[16:33:43] [main/ERROR]: Incompatible mods found!\n" +
        "net.fabricmc.loader.impl.FormattedException: Some of your mods are incompatible with the game or each other!\n" +
        "\tat net.fabricmc.loader.impl.FormattedException.ofLocalized(FormattedException.java:51)\n" +
        "\t... 3 more\n" +
        "\t - Mod 'Nature's Compass' (naturescompass) 26.3-2.5.1-fabric requires any version of fabric-api, which is missing!\n" +
        "\n" +
        "2026-10-30T16:33:43.658Z\tINFO\tmc-server-runner\tDone\n";

    private static Task<Minecraft> FabricAsync() =>
        CreateAsync("fabric", "FABRIC", "1.21.1", "1.21.1", FabricFeatures);

    private static async Task<ServerOperation> ExecuteAsync(Minecraft server, ServerOperationAcceptedDto accepted)
    {
        await server.Host.ExecuteAsync(accepted.OperationId);
        return await server.Host.OperationAsync(accepted.OperationId);
    }

    private static MemoryStream ModArchive(string name, string fabricModJson)
    {
        using var jar = ZipBuilder.Create(("fabric.mod.json", fabricModJson));
        return ZipBuilder.Create((name, jar.ToArray()));
    }

    private static void Stage(Minecraft server, string path)
    {
        server.Runtime.Directories.Add(path[..path.LastIndexOf('/')]);
        server.Runtime.Files.Add(path);
    }

    [Fact]
    public async Task AGameThatStopsWhileStartingIsReportedAtOnceWithTheEndOfItsLog()
    {
        await using var server = await FabricAsync();
        Stage(server, "/data/unloaded_mods/naturescompass.jar");
        server.Runtime.ReadinessFailure = new ContainerRuntimeException(
            ContainerFailureKind.Exited, "The service 'minecraft' stopped while starting (exit code 1).");
        server.Runtime.LogText = FabricLog;
        // The container exits, as the real one does.
        server.Runtime.OnWait = _ =>
        {
            foreach (var project in server.Runtime.Deployments.Keys.ToArray())
            {
                server.Runtime.Deployments[project] = false;
            }

            return Task.CompletedTask;
        };

        var operation = await ExecuteAsync(server, await server.ContentAsync(service => service.ChangeModAsync(
            Owner, server.ServerId, true, new ModChangeRequest("naturescompass.jar", WithoutBackup), default)));

        Assert.Equal(ServerOperationStatus.Failed, operation.Status);
        Assert.Equal("server_exited", operation.ErrorCode);
        Assert.Equal("The server stopped while starting (exit code 1). The last lines of its log are below.", operation.ErrorMessage);
        Assert.DoesNotContain("10 minutes", operation.ErrorMessage);
        var progress = MyServersMappingsProgress(operation);
        var log = progress.Issues.Where(issue => issue.Code == "server_log").Select(issue => issue.Message).ToArray();
        Assert.Contains(log, line => line.Contains("requires any version of fabric-api, which is missing!", StringComparison.Ordinal));
        // Stack frames and blank lines are left out.
        Assert.DoesNotContain(log, line => line.TrimStart().StartsWith("at ", StringComparison.Ordinal) || line.Contains("... 3 more"));
        Assert.DoesNotContain(log, line => line.Length == 0);
        Assert.NotEqual(ServerRuntimeState.Running, (await server.Host.InstanceAsync(server.ServerId)).RuntimeState);
    }

    [Theory]
    [InlineData(true, "server_exited")]
    [InlineData(false, "server_not_ready")]
    public async Task AProbeThatGivesUpIsReportedAsAStopIfTheGameIsNotRunning(bool gameStopped, string expected)
    {
        await using var server = await FabricAsync();
        Stage(server, "/data/unloaded_mods/naturescompass.jar");
        server.Runtime.ReadinessFailure = new ContainerRuntimeException(
            ContainerFailureKind.NotReady, "The service 'minecraft' reported itself unhealthy.");
        server.Runtime.LogText = FabricLog;
        server.Runtime.OnWait = _ =>
        {
            foreach (var project in server.Runtime.Deployments.Keys.ToArray())
            {
                server.Runtime.Deployments[project] = !gameStopped;
            }

            return Task.CompletedTask;
        };

        var operation = await ExecuteAsync(server, await server.ContentAsync(service => service.ChangeModAsync(
            Owner, server.ServerId, true, new ModChangeRequest("naturescompass.jar", WithoutBackup), default)));

        Assert.Equal(expected, operation.ErrorCode);
        Assert.Equal(gameStopped, operation.IssuesJson.Contains("fabric-api", StringComparison.Ordinal));
    }

    private static ServerOperationProgressDto MyServersMappingsProgress(ServerOperation operation) =>
        Application.Mappings.MyServersMappings.ToProgress(new ServerOperationEntry(
            operation.Id, operation.Type, operation.Status, operation.Stage, operation.StageCode, operation.StatusMessage,
            operation.ErrorCode, operation.ErrorMessage, operation.IssuesJson, operation.CreatedAt, operation.StartedAt,
            operation.UpdatedAt, operation.CompletedAt, operation.PayloadJson));

    [Fact]
    public async Task StagedModsAndWorldsCanBeDeletedButActiveOnesCannot()
    {
        await using var server = await FabricAsync();
        Stage(server, "/data/unloaded_mods/naturescompass.jar");
        Stage(server, "/data/mods/sodium.jar");
        server.Runtime.Directories.Add("/data/playvia_worlds");
        Stage(server, "/data/playvia_worlds/castle/level.dat");
        server.Runtime.Directories.Add("/data/playvia_worlds/castle/region");
        server.Runtime.Files.Add("/data/playvia_worlds/castle/region/r.0.0.mca");
        Stage(server, "/data/world/level.dat");
        await File.WriteAllTextAsync(Path.Combine(server.Storage, "server.properties"), "level-name=world\n");

        Task<ServerOperationAcceptedDto> DeleteAsync(ServerOperationType type, string name, bool confirm = true) =>
            server.ContentAsync(service => service.DeleteStagedAsync(
                Owner, server.ServerId, type, new StagedContentDeletionRequest(name, confirm), default));

        Assert.Equal("delete_unconfirmed", (await Assert.ThrowsAsync<ServerRequestException>(() =>
            DeleteAsync(ServerOperationType.ManageMods, "naturescompass.jar", confirm: false))).ErrorCode);
        Assert.Equal("world_invalid_name", (await Assert.ThrowsAsync<ServerRequestException>(() =>
            DeleteAsync(ServerOperationType.ManageWorlds, "../world"))).ErrorCode);

        server.Runtime.Calls.Clear();
        Assert.Equal(ServerOperationStatus.Succeeded,
            (await ExecuteAsync(server, await DeleteAsync(ServerOperationType.ManageMods, "naturescompass.jar"))).Status);
        Assert.Equal(ServerOperationStatus.Succeeded,
            (await ExecuteAsync(server, await DeleteAsync(ServerOperationType.ManageWorlds, "castle"))).Status);
        Assert.DoesNotContain(server.Runtime.Files, file => file.Contains("naturescompass") || file.Contains("/castle/"));
        // Staged content is not loaded, so the server keeps running.
        Assert.DoesNotContain("stop", server.Runtime.Calls);

        var active = await ExecuteAsync(server, await DeleteAsync(ServerOperationType.ManageMods, "sodium.jar"));
        Assert.Equal("content_not_found", active.ErrorCode);
        Assert.Contains("Deactivate it before deleting it", active.ErrorMessage);
        Assert.Equal("content_not_found", (await ExecuteAsync(server, await DeleteAsync(ServerOperationType.ManageWorlds, "world"))).ErrorCode);
        Assert.Contains("/data/mods/sodium.jar", server.Runtime.Files);
        Assert.Contains("/data/world/level.dat", server.Runtime.Files);
    }

    [Fact]
    public async Task MaintenanceModeRunsTheContainerWithoutTheGameForTheTerminal()
    {
        await using var server = await FabricAsync();
        Task<ServerOperationAcceptedDto> MaintenanceAsync(ServerOperationType type) =>
            server.ManageAsync(service => service.RequestMaintenanceAsync(Owner, server.ServerId, type, null, default));

        // The game must not run next to it.
        Assert.False((await server.ManageAsync(service => service.GetDetailsAsync(Owner, server.ServerId, default)))!.Actions.CanStartMaintenance);
        Assert.Equal("server_not_stopped", (await Assert.ThrowsAsync<ServerRequestException>(() =>
            MaintenanceAsync(ServerOperationType.StartMaintenance))).ErrorCode);

        await server.RunAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(), default));
        var stopped = (await server.ManageAsync(service => service.GetDetailsAsync(Owner, server.ServerId, default)))!;
        Assert.True(stopped.Actions.CanStartMaintenance);
        Assert.Equal(FeatureAvailability.Unavailable, stopped.ContainerTerminal.Availability);

        Assert.Equal(ServerOperationStatus.Succeeded,
            (await ExecuteAsync(server, await MaintenanceAsync(ServerOperationType.StartMaintenance))).Status);
        Assert.True(server.Runtime.MaintenanceRunning);
        var maintenance = (await server.ManageAsync(service => service.GetDetailsAsync(Owner, server.ServerId, default)))!;
        Assert.NotNull(maintenance.Server.MaintenanceSince);
        Assert.Equal(ServerRuntimeState.Stopped, maintenance.Server.RuntimeState);
        Assert.True(maintenance.Actions.CanStopMaintenance);
        Assert.False(maintenance.Actions.CanStartMaintenance);
        Assert.Equal(FeatureAvailability.Available, maintenance.ContainerTerminal.Availability);

        // The terminal opens in the maintenance container.
        await using (var scope = server.Host.CreateScope())
        {
            var session = await scope.ServiceProvider.GetRequiredService<IServerTerminalService>()
                .OpenAsync(Owner, server.ServerId, new TerminalSize(80, 24), default);
            Assert.Equal("minecraft (maintenance)", server.Runtime.ExecSessions[^1].Service);
            await session.TerminateAsync();
        }

        // Starting the game ends maintenance mode first.
        var started = await server.ManageAsync(async service =>
        {
            await using var scope = server.Host.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IServerLifecycleService>()
                .RequestOperationAsync(Owner, server.ServerId, ServerOperationType.Start, null, default);
        });
        Assert.Equal(ServerOperationStatus.Succeeded, (await ExecuteAsync(server, started)).Status);
        Assert.False(server.Runtime.MaintenanceRunning);
        Assert.Null((await server.Host.InstanceAsync(server.ServerId)).MaintenanceSince);
        Assert.Equal(ServerRuntimeState.Running, (await server.Host.InstanceAsync(server.ServerId)).RuntimeState);
    }

    [Fact]
    public async Task MaintenanceModeCanBeEndedWithoutStartingTheServer()
    {
        await using var server = await FabricAsync();
        await server.RunAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(), default));
        await server.RunAsync(service => service.RequestMaintenanceAsync(
            Owner, server.ServerId, ServerOperationType.StartMaintenance, null, default));
        Assert.Equal("maintenance_active", (await Assert.ThrowsAsync<ServerRequestException>(() => server.ManageAsync(service =>
            service.RequestMaintenanceAsync(Owner, server.ServerId, ServerOperationType.StartMaintenance, null, default)))).ErrorCode);

        await server.RunAsync(service => service.RequestMaintenanceAsync(
            Owner, server.ServerId, ServerOperationType.StopMaintenance, null, default));

        Assert.False(server.Runtime.MaintenanceRunning);
        var instance = await server.Host.InstanceAsync(server.ServerId);
        Assert.Null(instance.MaintenanceSince);
        Assert.Equal(ServerRuntimeState.Stopped, instance.RuntimeState);
        Assert.Equal("maintenance_not_active", (await Assert.ThrowsAsync<ServerRequestException>(() => server.ManageAsync(service =>
            service.RequestMaintenanceAsync(Owner, server.ServerId, ServerOperationType.StopMaintenance, null, default)))).ErrorCode);
    }

    [Fact]
    public async Task UploadedModsNameTheModsTheyRequire()
    {
        await using var server = await FabricAsync();
        using var archive = ModArchive("naturescompass.jar", """
            {"id":"naturescompass","version":"2.5.1",
             "depends":{"fabricloader":">=0.16","minecraft":"26.3","java":">=21","fabric-api":"*"}}
            """);

        var upload = await server.ContentAsync(service => service.UploadModsAsync(Owner, server.ServerId, archive, default));

        var note = Assert.Single(upload.Notes, item => item.Contains("requires", StringComparison.Ordinal));
        Assert.Equal("naturescompass.jar requires fabric-api. The server does not start unless that mod is active too.", note);
    }
}
