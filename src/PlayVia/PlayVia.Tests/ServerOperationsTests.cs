using System.IO.Compression;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;
using static PlayVia.Tests.ServerManagementTests;

namespace PlayVia.Tests;

public sealed class ServerOperationsTests
{
    private static readonly Guid Owner = ServerLifecycleHost.Owner;
    private static readonly BackupDecision WithoutBackup = new(false, true);
    private static readonly BackupDecision WithBackup = new(true, false);

    private static readonly string[] FabricFeatures = [.. VanillaFeatures, "mod-management"];

    private static Task<Minecraft> FabricAsync() =>
        CreateAsync("fabric", "FABRIC", "1.21.1", "1.21.1", FabricFeatures);

    private static async Task<ServerRequestException> RejectedAsync(Func<Task> action) =>
        await Assert.ThrowsAsync<ServerRequestException>(action);

    private static async Task<ServerOperation> ExecuteAsync(Minecraft server, ServerOperationAcceptedDto accepted)
    {
        await server.Host.ExecuteAsync(accepted.OperationId);
        return await server.Host.OperationAsync(accepted.OperationId);
    }

    private static MemoryStream ModArchive(params string[] names) =>
        ZipBuilder.Create(names
            .Select(name =>
            {
                using var jar = ZipBuilder.Create(("fabric.mod.json", $$"""{"id":"{{name.Replace(".jar", "")}}","version":"1.0"}"""));
                return (name, jar.ToArray());
            })
            .ToArray());

    [Fact]
    public async Task ImmediateAndGracefulStopsUseDifferentRuntimeActions()
    {
        await using var immediate = await CreateAsync();
        var killed = await ExecuteAsync(immediate, await immediate.ManageAsync(service => service.RequestShutdownAsync(
            Owner, immediate.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(ShutdownMode.Immediate), default)));
        Assert.Equal(ServerOperationStatus.Succeeded, killed.Status);
        Assert.Contains("kill", immediate.Runtime.Calls);
        Assert.DoesNotContain("stop", immediate.Runtime.Calls);
        Assert.Equal(ServerRuntimeState.Stopped, (await immediate.Host.InstanceAsync(immediate.ServerId)).RuntimeState);

        await using var graceful = await CreateAsync();
        await ExecuteAsync(graceful, await graceful.ManageAsync(service => service.RequestShutdownAsync(
            Owner, graceful.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(), default)));
        Assert.Contains("stop", graceful.Runtime.Calls);
        Assert.Equal(TimeSpan.FromSeconds(60), graceful.Runtime.LastStopGracePeriod);
    }

    [Fact]
    public async Task ShutdownRequestsAreValidatedOnTheBackend()
    {
        await using var server = await CreateAsync();
        Assert.Equal("countdown_requires_graceful", (await RejectedAsync(() => server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(ShutdownMode.Immediate, WarnPlayers: true), default)))).ErrorCode);
        Assert.Equal("mode_invalid", (await RejectedAsync(() => server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Stop, new ServerShutdownRequest((ShutdownMode)7), default)))).ErrorCode);

        // A countdown needs a verified console.
        await using var silent = await CreateAsync(features: ["player-count", "graceful-shutdown"]);
        Assert.Equal("feature_unavailable", (await RejectedAsync(() => silent.ManageAsync(service => service.RequestShutdownAsync(
            Owner, silent.ServerId, ServerOperationType.Restart, new ServerShutdownRequest(WarnPlayers: true), default)))).ErrorCode);

        // Conflicting operations are rejected while one is pending.
        await server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(), default));
        var conflict = await RejectedAsync(() => server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Restart, new ServerShutdownRequest(), default)));
        Assert.Equal("operation_in_progress", conflict.ErrorCode);
        Assert.Equal(ServerRequestFailureKind.Conflict, conflict.Kind);
    }

    [Fact]
    public async Task RestartStopsAndStartsTheSameRuntimeAndResetsUptime()
    {
        await using var server = await CreateAsync();
        var before = (await server.Host.InstanceAsync(server.ServerId)).RunningSince;
        server.Host.Clock.Now = DateTimeOffset.UtcNow.AddHours(1);

        var restart = await ExecuteAsync(server, await server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Restart, new ServerShutdownRequest(), default)));

        Assert.Equal(ServerOperationStatus.Succeeded, restart.Status);
        Assert.Equal(["inspect", "stop", "inspect", "start-existing"], server.Runtime.Calls.Where(call => call != "attach").Take(4));
        Assert.DoesNotContain("remove", server.Runtime.Calls);
        var instance = await server.Host.InstanceAsync(server.ServerId);
        Assert.Equal(ServerRuntimeState.Running, instance.RuntimeState);
        Assert.NotEqual(before, instance.RunningSince);

        await ExecuteAsync(server, await server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(), default)));
        Assert.Equal("server_not_running", (await RejectedAsync(() => server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Restart, new ServerShutdownRequest(), default)))).ErrorCode);
    }

    [Fact]
    public async Task CountdownWarnsPlayersBeforeStopping()
    {
        await using var server = await CreateAsync(settings: new Dictionary<string, string?>
        {
            ["ServerLifecycle:ShutdownWarningDuration"] = "00:00:01"
        });
        server.Runtime.OnExec = Console([]);

        var operation = await ExecuteAsync(server, await server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(WarnPlayers: true), default)));

        Assert.Equal(ServerOperationStatus.Succeeded, operation.Status);
        var broadcasts = server.Runtime.Commands.Where(command => command.Arguments[0] == "rcon-cli")
            .Select(command => command.Arguments[^1]).ToArray();
        Assert.Equal(["say The server will stop in 1 second.", "say The server will stop now."], broadcasts);
        Assert.Contains("\"countdownWarningsDelivered\":2", operation.ResultJson);
        Assert.Equal(ServerRuntimeState.Stopped, (await server.Host.InstanceAsync(server.ServerId)).RuntimeState);
    }

    [Fact]
    public async Task CancellingTheCountdownLeavesTheServerRunning()
    {
        await using var server = await CreateAsync(settings: new Dictionary<string, string?>
        {
            ["ServerLifecycle:ShutdownWarningDuration"] = "00:00:30"
        });
        server.Runtime.OnExec = Console([]);
        var accepted = await server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Restart, new ServerShutdownRequest(WarnPlayers: true), default));

        var execution = server.Host.ExecuteAsync(accepted.OperationId);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((await server.Host.OperationAsync(accepted.OperationId)).Stage != ServerOperationStage.WarningPlayers)
        {
            Assert.True(DateTime.UtcNow < deadline, "The countdown did not start.");
            await Task.Delay(50);
        }

        var details = (await server.ManageAsync(service => service.GetDetailsAsync(Owner, server.ServerId, default)))!;
        Assert.True(details.Actions.CanCancelCurrentOperation);
        await server.ManageAsync(async service =>
        {
            await service.CancelOperationAsync(Owner, server.ServerId, accepted.OperationId, default);
            return true;
        });
        await execution.WaitAsync(TimeSpan.FromSeconds(10));

        var operation = await server.Host.OperationAsync(accepted.OperationId);
        Assert.Equal(ServerOperationStatus.Cancelled, operation.Status);
        Assert.Equal("operation_cancelled", operation.ErrorCode);
        Assert.DoesNotContain("stop", server.Runtime.Calls);
        Assert.Equal(ServerRuntimeState.Running, (await server.Host.InstanceAsync(server.ServerId)).RuntimeState);
        Assert.Contains(server.Runtime.Commands, command => command.Arguments[^1] == "say The scheduled server restart was cancelled.");
    }

    [Fact]
    public async Task PendingOperationsCanBeCancelledAndFinishedOnesCannot()
    {
        await using var server = await CreateAsync();
        var pending = await server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(), default));
        await server.ManageAsync(async service =>
        {
            await service.CancelOperationAsync(Owner, server.ServerId, pending.OperationId, default);
            return true;
        });
        await server.Host.ExecuteAsync(pending.OperationId);

        Assert.Equal(ServerOperationStatus.Cancelled, (await server.Host.OperationAsync(pending.OperationId)).Status);
        Assert.Empty(server.Runtime.Calls);

        var foreign = await RejectedAsync(() => server.ManageAsync(async service =>
        {
            await service.CancelOperationAsync(ServerLifecycleHost.OtherOwner, server.ServerId, pending.OperationId, default);
            return true;
        }));
        Assert.Equal(ServerRequestFailureKind.NotFound, foreign.Kind);
        Assert.Equal("operation_not_cancellable", (await RejectedAsync(() => server.ManageAsync(async service =>
        {
            await service.CancelOperationAsync(Owner, server.ServerId, pending.OperationId, default);
            return true;
        }))).ErrorCode);
    }

    [Fact]
    public async Task ConfigurationChangesRecreateTheContainerWithTheSameVolumes()
    {
        await using var server = await CreateAsync();
        string? rendered = null;
        server.Runtime.OnCreate = async request =>
        {
            await using var stream = await request.Workspace.OpenReadAsync("docker-compose.yml", default);
            rendered = await new StreamReader(stream).ReadToEndAsync();
        };
        var project = $"playvia-server-{server.ServerId:N}";
        var volumesBefore = server.Runtime.Volumes[project].ToArray();

        var configuration = await server.ManageAsync(service => service.GetConfigurationAsync(Owner, server.ServerId, default));
        Assert.Equal(1, configuration.Revision);
        Assert.Equal("Hello World", configuration.Fields.Single(field => field.Id == "server-name").Value.GetString());
        Assert.Equal(FeatureAvailability.Available, configuration.Feature.Availability);

        var values = new Dictionary<string, JsonElement>
        {
            ["server-name"] = JsonSerializer.SerializeToElement("New Name"),
            ["max-players"] = JsonSerializer.SerializeToElement(12)
        };
        Assert.Equal("backup_decision_required", (await RejectedAsync(() => server.ManageAsync(service => service.UpdateConfigurationAsync(
            Owner, server.ServerId, new UpdateServerConfigurationRequest(values, 1, new BackupDecision(false, false)), default)))).ErrorCode);
        Assert.Equal("configuration_invalid", (await RejectedAsync(() => server.ManageAsync(service => service.UpdateConfigurationAsync(
            Owner, server.ServerId,
            new UpdateServerConfigurationRequest(new Dictionary<string, JsonElement> { ["max-players"] = JsonSerializer.SerializeToElement(1000) }, 1, WithoutBackup),
            default)))).ErrorCode);
        Assert.Equal("configuration_changed", (await RejectedAsync(() => server.ManageAsync(service => service.UpdateConfigurationAsync(
            Owner, server.ServerId, new UpdateServerConfigurationRequest(values, 7, WithoutBackup), default)))).ErrorCode);
        Assert.Equal(1, (await server.Host.InstanceAsync(server.ServerId)).ConfigurationRevision);

        var operation = await ExecuteAsync(server, await server.ManageAsync(service => service.UpdateConfigurationAsync(
            Owner, server.ServerId, new UpdateServerConfigurationRequest(values, 1, WithBackup), default)));

        Assert.Equal(ServerOperationStatus.Succeeded, operation.Status);
        Assert.Contains("recreate", server.Runtime.Calls);
        Assert.DoesNotContain("remove", server.Runtime.Calls);
        Assert.Equal(volumesBefore, server.Runtime.Volumes[project]);
        Assert.Contains("SERVER_NAME: \"New Name\"", rendered);
        var instance = await server.Host.InstanceAsync(server.ServerId);
        Assert.Equal(2, instance.ConfigurationRevision);
        Assert.Contains("New Name", instance.ConfigurationJson);
        Assert.Equal(ServerRuntimeState.Running, instance.RuntimeState);
        Assert.Contains(project + "_data", instance.RuntimeMetadataJson);

        var backups = await server.ManageAsync(service => service.GetBackupsAsync(Owner, server.ServerId, default));
        Assert.True(backups.IsMock);
        Assert.Contains("no data was copied", backups.Notice);
        var backup = Assert.Single(backups.Backups);
        Assert.True(backup.IsMock);
        Assert.Equal(operation.Id, backup.OperationId);
    }

    [Fact]
    public async Task RecreationThatLosesAVolumeFailsInsteadOfStartingWithEmptyData()
    {
        await using var server = await CreateAsync();
        server.Runtime.RecreateDropsVolumes = true;
        var values = new Dictionary<string, JsonElement> { ["server-name"] = JsonSerializer.SerializeToElement("Other Name") };

        var operation = await ExecuteAsync(server, await server.ManageAsync(service => service.UpdateConfigurationAsync(
            Owner, server.ServerId, new UpdateServerConfigurationRequest(values, 1, WithoutBackup), default)));

        Assert.Equal(ServerOperationStatus.Failed, operation.Status);
        Assert.Equal("server_storage_mismatch", operation.ErrorCode);
        Assert.DoesNotContain("start-existing", server.Runtime.Calls);
        Assert.DoesNotContain("remove", server.Runtime.Calls);
    }

    [Fact]
    public async Task DelayedConfigurationOperationsNeverApplyAnOlderRevision()
    {
        await using var server = await CreateAsync();
        var accepted = await server.ManageAsync(service => service.UpdateConfigurationAsync(
            Owner, server.ServerId,
            new UpdateServerConfigurationRequest(new Dictionary<string, JsonElement> { ["server-name"] = JsonSerializer.SerializeToElement("Old Change") }, 1, WithoutBackup),
            default));
        await using (var scope = server.Host.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
            var instance = await database.ServerInstances.SingleAsync(item => item.Id == server.ServerId);
            instance.ConfigurationRevision = 3;
            await database.SaveChangesAsync();
        }

        var operation = await ExecuteAsync(server, accepted);
        Assert.Equal("configuration_superseded", operation.ErrorCode);
        Assert.DoesNotContain("recreate", server.Runtime.Calls);
    }

    [Fact]
    public async Task ModsAreStagedActivatedAndDeactivatedWithoutOverwriting()
    {
        await using var server = await FabricAsync();
        var mods = await server.ContentAsync(service => service.GetModsAsync(Owner, server.ServerId, default));
        Assert.Equal(FeatureAvailability.Available, mods.Feature.Availability);
        Assert.Equal("/data/mods", mods.ActiveDirectory);
        Assert.Empty(mods.Active);

        using var archive = ModArchive("sodium.jar");
        var upload = await server.ContentAsync(service => service.UploadModsAsync(Owner, server.ServerId, archive, default));
        Assert.Equal("sodium.jar", Assert.Single(upload.Files).Name);
        var uploadDirectory = Path.Combine(server.Host.ServerDirectory, "uploads");
        Assert.Single(Directory.GetDirectories(uploadDirectory));

        var staged = await ExecuteAsync(server, upload.Operation);
        Assert.Equal(ServerOperationStatus.Succeeded, staged.Status);
        Assert.Contains("/data/unloaded_mods/sodium.jar", server.Runtime.Files);
        Assert.Empty(Directory.GetDirectories(uploadDirectory));
        // Staging changes nothing that is loaded, so the server keeps running.
        Assert.DoesNotContain("stop", server.Runtime.Calls);

        Assert.Equal("backup_decision_required", (await RejectedAsync(() => server.ContentAsync(service => service.ChangeModAsync(
            Owner, server.ServerId, true, new ModChangeRequest("sodium.jar", new BackupDecision(false, false)), default)))).ErrorCode);
        Assert.Equal("mod_invalid_name", (await RejectedAsync(() => server.ContentAsync(service => service.ChangeModAsync(
            Owner, server.ServerId, true, new ModChangeRequest("../../etc/passwd", WithoutBackup), default)))).ErrorCode);

        var activated = await ExecuteAsync(server, await server.ContentAsync(service => service.ChangeModAsync(
            Owner, server.ServerId, true, new ModChangeRequest("sodium.jar", WithoutBackup), default)));
        Assert.Equal(ServerOperationStatus.Succeeded, activated.Status);
        Assert.Contains("/data/mods/sodium.jar", server.Runtime.Files);
        Assert.DoesNotContain("/data/unloaded_mods/sodium.jar", server.Runtime.Files);
        Assert.Contains("stop", server.Runtime.Calls);
        Assert.Equal(ServerRuntimeState.Running, (await server.Host.InstanceAsync(server.ServerId)).RuntimeState);

        // A second upload with the same name is rejected and the active mod stays.
        using var duplicate = ModArchive("sodium.jar");
        var conflict = await ExecuteAsync(server, (await server.ContentAsync(service =>
            service.UploadModsAsync(Owner, server.ServerId, duplicate, default))).Operation);
        Assert.Equal("content_conflict", conflict.ErrorCode);
        Assert.Contains("/data/mods/sodium.jar", server.Runtime.Files);
        Assert.Empty(Directory.GetDirectories(uploadDirectory));

        var deactivated = await ExecuteAsync(server, await server.ContentAsync(service => service.ChangeModAsync(
            Owner, server.ServerId, false, new ModChangeRequest("sodium.jar", WithBackup), default)));
        Assert.Equal(ServerOperationStatus.Succeeded, deactivated.Status);
        var listed = await server.ContentAsync(service => service.GetModsAsync(Owner, server.ServerId, default));
        Assert.Empty(listed.Active);
        Assert.Equal("sodium.jar", Assert.Single(listed.Staged).Name);
    }

    [Theory]
    [InlineData("traversal")]
    [InlineData("absolute")]
    [InlineData("symlink")]
    [InlineData("duplicate")]
    [InlineData("too-many")]
    [InlineData("too-large")]
    [InlineData("expands-too-much")]
    public async Task UnsafeArchivesAreRejectedBeforeAnythingIsStaged(string kind)
    {
        await using var server = await CreateAsync("fabric", "FABRIC", "1.21.1", "1.21.1", FabricFeatures, settings: new Dictionary<string, string?>
        {
            ["ServerContent:Mods:MaxArchiveBytes"] = "200000",
            ["ServerContent:Mods:MaxTotalUncompressedBytes"] = "300000",
            ["ServerContent:Mods:MaxEntryCount"] = "20"
        });
        var jar = ModArchive("a.jar").ToArray();
        MemoryStream archive = kind switch
        {
            "traversal" => ZipBuilder.Create(("../evil.jar", jar)),
            "absolute" => ZipBuilder.Create(("/etc/evil.jar", jar)),
            "symlink" => ZipBuilder.Create(("link.jar", "/etc/passwd"u8.ToArray(), (int?)(0xA1FF << 16))),
            "duplicate" => ZipBuilder.Create(("a.jar", jar), ("A.jar", jar)),
            "too-many" => ZipBuilder.Create(Enumerable.Range(0, 25).Select(index => ($"m{index}.jar", jar)).ToArray()),
            "too-large" => ZipBuilder.Create(("big.jar", RandomNumberGenerator(250_000))),
            _ => ZipBuilder.Create(("bomb.jar", new byte[400_000]))
        };

        using (archive)
        {
            var rejected = await RejectedAsync(() => server.ContentAsync(service => service.UploadModsAsync(Owner, server.ServerId, archive, default)));
            Assert.Equal("archive_invalid", rejected.ErrorCode);
        }

        var uploads = Path.Combine(server.Host.ServerDirectory, "uploads");
        Assert.True(!Directory.Exists(uploads) || Directory.GetDirectories(uploads).Length == 0);
        Assert.Empty(server.Runtime.Copies);
        Assert.Null((await server.ManageAsync(service => service.GetDetailsAsync(Owner, server.ServerId, default)))!.Server.CurrentOperation);
    }

    private static byte[] RandomNumberGenerator(int length) =>
        System.Security.Cryptography.RandomNumberGenerator.GetBytes(length);

    [Fact]
    public async Task IncompatibleModsAndServersWithoutModSupportAreRejected()
    {
        await using var fabric = await FabricAsync();
        using var forge = ZipBuilder.Create(("jei.jar", ZipBuilder.Create(("META-INF/mods.toml", "modId=\"jei\"\nversion=\"1\"")).ToArray()));
        var incompatible = await RejectedAsync(() => fabric.ContentAsync(service => service.UploadModsAsync(Owner, fabric.ServerId, forge, default)));
        Assert.Equal("content_invalid", incompatible.ErrorCode);
        Assert.Equal("mod_incompatible", Assert.Single(incompatible.Issues).Code);

        await using var vanilla = await CreateAsync();
        using var archive = ModArchive("sodium.jar");
        Assert.Equal("feature_unavailable", (await RejectedAsync(() => vanilla.ContentAsync(service =>
            service.UploadModsAsync(Owner, vanilla.ServerId, archive, default)))).ErrorCode);
        var listing = await vanilla.ContentAsync(service => service.GetModsAsync(Owner, vanilla.ServerId, default));
        Assert.Equal(FeatureAvailability.Unsupported, listing.Feature.Availability);
        Assert.Empty(vanilla.Runtime.Commands);
    }

    [Fact]
    public async Task WorldsAreStagedAndSwitchedWhileThePreviousWorldIsKept()
    {
        await using var server = await CreateAsync();
        server.Runtime.Files.Add("/data/world/level.dat");
        server.Runtime.Directories.Add("/data/world");

        using var archive = ZipBuilder.Create(("castle/level.dat", "castle"), ("castle/region/r.0.0.mca", "region"));
        Assert.Equal("world_exists", (await RejectedAsync(() => server.ContentAsync(service =>
            service.UploadWorldAsync(Owner, server.ServerId, "world", archive, default)))).ErrorCode);
        var upload = await server.ContentAsync(service => service.UploadWorldAsync(Owner, server.ServerId, "castle", archive, default));
        Assert.Equal(ServerOperationStatus.Succeeded, (await ExecuteAsync(server, upload.Operation)).Status);
        Assert.Contains("/data/playvia_worlds/castle/region/r.0.0.mca", server.Runtime.Files);

        var worlds = await server.ContentAsync(service => service.GetWorldsAsync(Owner, server.ServerId, default));
        Assert.Equal([("world", true), ("castle", false)], worlds.Worlds.Select(world => (world.Name, world.IsActive)));

        Assert.Equal("world_replace_unconfirmed", (await RejectedAsync(() => server.ContentAsync(service => service.ActivateWorldAsync(
            Owner, server.ServerId, new WorldActivationRequest("castle", false, WithBackup), default)))).ErrorCode);

        var switched = await ExecuteAsync(server, await server.ContentAsync(service => service.ActivateWorldAsync(
            Owner, server.ServerId, new WorldActivationRequest("castle", true, WithBackup), default)));

        Assert.Equal(ServerOperationStatus.Succeeded, switched.Status);
        Assert.Contains("/data/world/region/r.0.0.mca", server.Runtime.Files);
        var previous = Assert.Single(server.Runtime.Files, file => file.StartsWith("/data/playvia_worlds/world-replaced-", StringComparison.Ordinal));
        Assert.EndsWith("/level.dat", previous);
        Assert.Equal(2, server.Runtime.Files.Count(file => file.EndsWith("/level.dat", StringComparison.Ordinal)));
        Assert.Equal(ServerRuntimeState.Running, (await server.Host.InstanceAsync(server.ServerId)).RuntimeState);
    }

    [Fact]
    public async Task AFailedWorldSwitchRestoresThePreviousWorld()
    {
        await using var server = await CreateAsync();
        server.Runtime.Files.Add("/data/world/level.dat");
        server.Runtime.Directories.Add("/data/world");
        server.Runtime.Files.Add("/data/playvia_worlds/castle/level.dat");
        server.Runtime.Directories.Add("/data/playvia_worlds");
        server.Runtime.Directories.Add("/data/playvia_worlds/castle");
        server.Runtime.OnExec = arguments =>
            arguments[0] == "mv" && arguments[^2] == "/data/playvia_worlds/castle"
                ? new ContainerCommandResult(1, "", false)
                : null;

        var operation = await ExecuteAsync(server, await server.ContentAsync(service => service.ActivateWorldAsync(
            Owner, server.ServerId, new WorldActivationRequest("castle", true, WithoutBackup), default)));

        Assert.Equal(ServerOperationStatus.Failed, operation.Status);
        Assert.Equal("world_switch_failed", operation.ErrorCode);
        Assert.Contains("previous world was restored", operation.ErrorMessage);
        Assert.Contains("/data/world/level.dat", server.Runtime.Files);
        Assert.Contains("/data/playvia_worlds/castle/level.dat", server.Runtime.Files);
        Assert.Equal(ServerRuntimeState.Stopped, (await server.Host.InstanceAsync(server.ServerId)).RuntimeState);
    }
}
