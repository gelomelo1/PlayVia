using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using static PlayVia.Tests.ServerManagementTests;

namespace PlayVia.Tests;

// The restart choices (graceful now, graceful after a five-minute warning
// with the owner's message, kill as an explicit fallback), the persisted
// schedule, and MOTD changes through server.properties with a restart.
public sealed class RestartAndMotdTests : IDisposable
{
    private static readonly Guid Owner = ServerLifecycleHost.Owner;
    private static readonly string[] MotdFeatures = [.. VanillaFeatures, "motd"];

    private readonly string storage = Path.Combine(Path.GetTempPath(), "playvia-motd-" + Guid.NewGuid().ToString("N"));

    public RestartAndMotdTests() => Directory.CreateDirectory(storage);

    public void Dispose() => Directory.Delete(storage, recursive: true);

    private static async Task<ServerOperation> ExecuteAsync(Minecraft server, ServerOperationAcceptedDto accepted)
    {
        await server.Host.ExecuteAsync(accepted.OperationId);
        return await server.Host.OperationAsync(accepted.OperationId);
    }

    private static async Task<ServerRequestException> RejectedAsync(Func<Task> action) =>
        await Assert.ThrowsAsync<ServerRequestException>(action);

    private static string[] Broadcasts(Minecraft server) =>
        server.Runtime.Commands.Where(command => command.Arguments[0] == "rcon-cli")
            .Select(command => command.Arguments[^1])
            .Where(command => command.StartsWith("say ", StringComparison.Ordinal))
            .ToArray();

    [Fact]
    public async Task AWarnedRestartBroadcastsTheOwnersMessageAndPersistsItsSchedule()
    {
        await using var server = await CreateAsync(settings: new Dictionary<string, string?>
        {
            ["ServerLifecycle:ShutdownWarningDuration"] = "00:00:02"
        });
        server.Runtime.OnExec = Console([]);
        var accepted = await server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Restart,
            new ServerShutdownRequest(WarnPlayers: true, WarningMessage: "  Back in a minute with the new map!  "), default));

        var execution = server.Host.ExecuteAsync(accepted.OperationId);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        ServerOperation running;
        while ((running = await server.Host.OperationAsync(accepted.OperationId)).ScheduledFor is null)
        {
            Assert.True(DateTime.UtcNow < deadline, "No schedule was recorded.");
            await Task.Delay(20);
        }

        // The backend owns the schedule; the details show it while the countdown runs.
        Assert.Equal(ServerOperationStage.WarningPlayers, running.Stage);
        var details = (await server.ManageAsync(service => service.GetDetailsAsync(Owner, server.ServerId, default)))!;
        Assert.Equal(running.ScheduledFor, details.Server.CurrentOperation!.ScheduledFor);
        Assert.Equal(120, details.Actions.MaxWarningMessageLength);

        await execution.WaitAsync(TimeSpan.FromSeconds(20));
        var operation = await server.Host.OperationAsync(accepted.OperationId);
        Assert.Equal(ServerOperationStatus.Succeeded, operation.Status);
        Assert.Null(operation.ScheduledFor);
        Assert.Equal(
            ["say The server will restart in 2 seconds. Back in a minute with the new map!",
             "say The server will restart now."],
            Broadcasts(server));
        // Graceful, then started again on the same deployment (and its volumes).
        Assert.Equal(TimeSpan.FromSeconds(60), server.Runtime.LastStopGracePeriod);
        Assert.DoesNotContain("kill", server.Runtime.Calls);
        Assert.DoesNotContain("recreate", server.Runtime.Calls);
        Assert.Equal(ServerRuntimeState.Running, (await server.Host.InstanceAsync(server.ServerId)).RuntimeState);
    }

    [Fact]
    public async Task AnImmediateGracefulRestartStopsGracefullyWithoutAWarning()
    {
        await using var server = await CreateAsync();
        server.Runtime.OnExec = Console([]);
        var operation = await ExecuteAsync(server, await server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Restart, new ServerShutdownRequest(ShutdownMode.Graceful), default)));

        Assert.Equal(ServerOperationStatus.Succeeded, operation.Status);
        // Graceful means a stop signal with the configured grace period, never a kill.
        Assert.Contains("stop", server.Runtime.Calls);
        Assert.DoesNotContain("kill", server.Runtime.Calls);
        Assert.Equal(TimeSpan.FromSeconds(60), server.Runtime.LastStopGracePeriod);
        Assert.Empty(Broadcasts(server));
        Assert.Null(operation.ScheduledFor);
        var steps = ServerOperationStages.Plan(operation.Type, ServerOperationPayload.Parse(operation.PayloadJson));
        Assert.DoesNotContain(ServerOperationStage.WarningPlayers, steps);
        Assert.Empty(ServerOperationResult.Notes(operation.ResultJson));
    }

    [Fact]
    public async Task AGracefulStopThatRunsOutOfTimeIsReportedAsForced()
    {
        await using var server = await CreateAsync();
        // The runtime reports SIGKILL: the grace period ended before the game exited.
        server.Runtime.StoppedExitCode = 137;
        var operation = await ExecuteAsync(server, await server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Restart, new ServerShutdownRequest(), default)));

        Assert.Equal(ServerOperationStatus.Succeeded, operation.Status);
        var note = Assert.Single(ServerOperationResult.Notes(operation.ResultJson));
        Assert.Contains("did not shut down within 60 seconds and was forced to stop", note);

        // A kill the owner chose is not reported as a timeout.
        await using var killed = await CreateAsync();
        killed.Runtime.StoppedExitCode = 137;
        var immediate = await ExecuteAsync(killed, await killed.ManageAsync(service => service.RequestShutdownAsync(
            Owner, killed.ServerId, ServerOperationType.Restart, new ServerShutdownRequest(ShutdownMode.Immediate), default)));
        Assert.Empty(ServerOperationResult.Notes(immediate.ResultJson));
    }

    [Fact]
    public async Task ARestartIsNotPerformedWhenTheFirstWarningCannotBeSent()
    {
        await using var server = await CreateAsync(settings: new Dictionary<string, string?>
        {
            ["ServerLifecycle:ShutdownWarningDuration"] = "00:00:01"
        });
        server.Runtime.OnExec = arguments => arguments[0] == "rcon-cli"
            ? new Application.Dtos.VersionUploads.ContainerCommandResult(1, "", false, "Failed to connect to RCON serverdial tcp: connection refused")
            : null;

        var operation = await ExecuteAsync(server, await server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Restart, new ServerShutdownRequest(WarnPlayers: true), default)));

        Assert.Equal(ServerOperationStatus.Failed, operation.Status);
        Assert.Equal("countdown_warning_failed", operation.ErrorCode);
        Assert.Contains("keeps running", operation.ErrorMessage);
        Assert.DoesNotContain("stop", server.Runtime.Calls);
        Assert.Null(operation.ScheduledFor);
        Assert.Equal(ServerRuntimeState.Running, (await server.Host.InstanceAsync(server.ServerId)).RuntimeState);
    }

    [Fact]
    public async Task RestartChoicesAreValidatedOnTheBackend()
    {
        await using var server = await CreateAsync();
        async Task<string> Rejected(ServerShutdownRequest request) =>
            (await RejectedAsync(() => server.ManageAsync(service => service.RequestShutdownAsync(
                Owner, server.ServerId, ServerOperationType.Restart, request, default)))).ErrorCode;

        Assert.Equal("mode_invalid", await Rejected(new ServerShutdownRequest((ShutdownMode)9)));
        Assert.Equal("countdown_requires_graceful", await Rejected(new ServerShutdownRequest(ShutdownMode.Immediate, WarnPlayers: true)));
        Assert.Equal("warning_message_requires_countdown", await Rejected(new ServerShutdownRequest(WarningMessage: "hi")));
        Assert.Equal("warning_message_invalid", await Rejected(new ServerShutdownRequest(WarnPlayers: true, WarningMessage: new string('a', 121))));
        Assert.Equal("warning_message_invalid", await Rejected(new ServerShutdownRequest(WarnPlayers: true, WarningMessage: "two\nlines")));
        Assert.Equal("warning_message_invalid", await Rejected(new ServerShutdownRequest(WarnPlayers: true, WarningMessage: "§4red")));

        // Changes that restart the server use the same rules.
        var world = await RejectedAsync(() => server.ContentAsync(service => service.ActivateWorldAsync(
            Owner, server.ServerId,
            new WorldActivationRequest("castle", true, new BackupDecision(false, true), Restart: new ServerRestartOptions(ShutdownMode.Immediate, true)),
            default)));
        Assert.Equal("countdown_requires_graceful", world.ErrorCode);
    }

    [Fact]
    public async Task AChangeThatRestartsTheServerWarnsPlayersFirstWhenAsked()
    {
        await using var server = await CreateAsync(settings: new Dictionary<string, string?>
        {
            ["ServerLifecycle:ShutdownWarningDuration"] = "00:00:01"
        });
        server.Runtime.OnExec = Console([]);
        server.Runtime.Directories.Add("/data/playvia_worlds");
        server.Runtime.Directories.Add("/data/playvia_worlds/castle");
        server.Runtime.Files.Add("/data/playvia_worlds/castle/level.dat");
        server.Runtime.Directories.Add("/data/world");
        server.Runtime.Files.Add("/data/world/level.dat");

        var operation = await ExecuteAsync(server, await server.ContentAsync(service => service.ActivateWorldAsync(
            Owner, server.ServerId,
            new WorldActivationRequest("castle", true, new BackupDecision(false, true),
                Restart: new ServerRestartOptions(WarnPlayers: true, WarningMessage: "New map incoming")),
            default)));

        Assert.Equal(ServerOperationStatus.Succeeded, operation.Status);
        Assert.Equal(
            ["say The server will restart in 1 second. New map incoming", "say The server will restart now."],
            Broadcasts(server));
        // The world keeps its name; the replaced one is kept under its own.
        Assert.Contains("/data/castle/level.dat", server.Runtime.Files);
        Assert.Contains("/data/playvia_worlds/world/level.dat", server.Runtime.Files);
    }

    private async Task<Minecraft> MotdServerAsync(bool running = true, IReadOnlyDictionary<string, string?>? settings = null)
    {
        var server = await CreateAsync(features: MotdFeatures, running: running, settings: settings);
        server.Runtime.LocalStorage = storage;
        // The file as the image and Minecraft wrote it, with a secret and comments.
        await File.WriteAllTextAsync(Path.Combine(storage, "server.properties"),
            "#Minecraft server properties\n#Thu Oct 29 21:46:17 UTC 2026\nenable-rcon=true\nmotd=A Vanilla Minecraft Server powered by Docker\n" +
            "rcon.password=b9e688c592749f52522da3b0\nmax-players=20\n");
        server.Slp.Respond = _ => new GameMonitorSnapshot(
            MonitoringAvailability.Available, null, 0, 20, "1.21", Motd: CurrentMotdShown(), ObservedAt: DateTimeOffset.UtcNow);
        return server;
    }

    // What the fake server reports: the file's MOTD without formatting codes.
    private string CurrentMotdShown()
    {
        var line = File.ReadAllLines(Path.Combine(storage, "server.properties")).Single(item => item.StartsWith("motd=", StringComparison.Ordinal));
        return System.Text.RegularExpressions.Regex.Replace(
            Application.Services.PropertiesFile.Read(line, "motd")!, "§.", string.Empty);
    }

    [Fact]
    public async Task TheMotdIsReadFromTheConfigurationFileAndTheRunningServer()
    {
        await using var server = await MotdServerAsync();
        var motd = await server.MotdAsync(service => service.GetAsync(Owner, server.ServerId, default));

        Assert.Equal(FeatureAvailability.Available, motd.Feature.Availability);
        Assert.Equal("A Vanilla Minecraft Server powered by Docker", motd.Configured);
        Assert.Equal("A Vanilla Minecraft Server powered by Docker", motd.Live);
        Assert.True(motd.AppliesAfterRestart);
        Assert.False(motd.RestartPending);
        // The game's rules and explanations come from its adapter.
        Assert.Equal((150, 2), (motd.MaxLength, motd.MaxLines));
        Assert.Contains("formatting codes", motd.InputHelp);
        Assert.StartsWith("Minecraft reads the MOTD", motd.ApplyBehavior);
        // The file is read as the game's user, never as root, and no path or secret is returned.
        Assert.All(server.Runtime.FileCommands, command => Assert.Equal("1000:1000", command.User));
        Assert.DoesNotContain("rcon", System.Text.Json.JsonSerializer.Serialize(motd), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ChangingTheMotdRewritesOnlyItsEntryAndRestartsTheServer()
    {
        await using var server = await MotdServerAsync();
        var accepted = await server.MotdAsync(service => service.UpdateAsync(
            Owner, server.ServerId, new UpdateMotdRequest("§aWelcome to §lPlayVia\nSecond line"), default));
        Assert.Equal(ServerOperationType.UpdateMotd, accepted.Type);
        var operation = await ExecuteAsync(server, accepted);

        Assert.Equal(ServerOperationStatus.Succeeded, operation.Status);
        Assert.Equal(
            "#Minecraft server properties\n#Thu Oct 29 21:46:17 UTC 2026\nenable-rcon=true\n" +
            "motd=\\u00A7aWelcome to \\u00A7lPlayVia\\nSecond line\n" +
            "rcon.password=b9e688c592749f52522da3b0\nmax-players=20\n",
            await File.ReadAllTextAsync(Path.Combine(storage, "server.properties")));
        // Stopped gracefully (no warning requested), started again and confirmed live.
        Assert.Equal(TimeSpan.FromSeconds(60), server.Runtime.LastStopGracePeriod);
        Assert.Contains("start-existing", server.Runtime.Calls);
        Assert.Contains("\"verifiedLive\":true", operation.ResultJson);
        Assert.Equal(ServerRuntimeState.Running, (await server.Host.InstanceAsync(server.ServerId)).RuntimeState);
        Assert.Equal("§aWelcome to §lPlayVia\nSecond line",
            (await server.MotdAsync(service => service.GetAsync(Owner, server.ServerId, default))).Configured);
    }

    [Fact]
    public async Task AMotdChangeIsNotReportedAsAppliedWhenTheServerShowsAnotherOne()
    {
        await using var server = await MotdServerAsync();
        // The restarted server still reports the old MOTD (for example because its image rewrote the file).
        server.Slp.Respond = _ => new GameMonitorSnapshot(
            MonitoringAvailability.Available, null, 0, 20, "1.21", Motd: "Something else", ObservedAt: DateTimeOffset.UtcNow);
        var operation = await ExecuteAsync(server, await server.MotdAsync(service => service.UpdateAsync(
            Owner, server.ServerId, new UpdateMotdRequest("Hello"), default)));

        Assert.Equal(ServerOperationStatus.Failed, operation.Status);
        Assert.Equal("motd_not_applied", operation.ErrorCode);
    }

    [Fact]
    public async Task AStoppedServerGetsTheMotdWithoutARestart()
    {
        await using var server = await MotdServerAsync(running: false);
        var operation = await ExecuteAsync(server, await server.MotdAsync(service => service.UpdateAsync(
            Owner, server.ServerId, new UpdateMotdRequest("Opening soon"), default)));

        Assert.Equal(ServerOperationStatus.Succeeded, operation.Status);
        Assert.DoesNotContain("start-existing", server.Runtime.Calls);
        Assert.Contains("after its next start", Assert.Single(ServerOperationResult.Notes(operation.ResultJson)));
        Assert.Contains("motd=Opening soon\n", await File.ReadAllTextAsync(Path.Combine(storage, "server.properties")));
        // Changes were made in a temporary container of the stopped service.
        Assert.Contains(server.Runtime.FileCommands, command => !command.Running && command.Arguments[4] == "write");
    }

    [Fact]
    public async Task MotdChangesAreValidatedAndNeedTheVerifiedFeature()
    {
        await using var server = await MotdServerAsync();
        Assert.Equal("motd_required", (await RejectedAsync(() => server.MotdAsync(service => service.UpdateAsync(
            Owner, server.ServerId, new UpdateMotdRequest("   "), default)))).ErrorCode);
        Assert.Equal("motd_invalid", (await RejectedAsync(() => server.MotdAsync(service => service.UpdateAsync(
            Owner, server.ServerId, new UpdateMotdRequest("one\ntwo\nthree"), default)))).ErrorCode);
        Assert.Equal("motd_invalid", (await RejectedAsync(() => server.MotdAsync(service => service.UpdateAsync(
            Owner, server.ServerId, new UpdateMotdRequest("bad §z code"), default)))).ErrorCode);
        Assert.Equal("motd_too_long", (await RejectedAsync(() => server.MotdAsync(service => service.UpdateAsync(
            Owner, server.ServerId, new UpdateMotdRequest(new string('m', 151)), default)))).ErrorCode);

        // A version that does not declare the feature keeps it visible but unusable.
        await using var undeclared = await CreateAsync();
        var motd = await undeclared.MotdAsync(service => service.GetAsync(Owner, undeclared.ServerId, default));
        Assert.Equal(FeatureAvailability.Unsupported, motd.Feature.Availability);
        Assert.Null(motd.Configured);
        Assert.Equal("feature_unavailable", (await RejectedAsync(() => undeclared.MotdAsync(service => service.UpdateAsync(
            Owner, undeclared.ServerId, new UpdateMotdRequest("Hello"), default)))).ErrorCode);
    }
}
