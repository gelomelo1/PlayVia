using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;
using PlayVia.Application.Services.Adapters;
using PlayVia.Domain.Enums;

namespace PlayVia.Tests;

// Administrative adapter features, bounded content listings, and the
// real-time terminal and console sessions, with the real services and a fake
// container runtime.
public sealed class ServerAdministrationAndSessionTests
{
    private static readonly string[] ManagedFeatures =
    [
        .. ServerManagementTests.VanillaFeatures,
        "player-kick", "whitelist", "server-logs", "player-messages", "operators"
    ];

    private static Task<ServerManagementTests.Minecraft> CreateAsync(
        bool running = true,
        string[]? features = null,
        IReadOnlyDictionary<string, string?>? settings = null) =>
        ServerManagementTests.CreateAsync(features: features ?? ManagedFeatures, running: running, settings: settings);

    private static async Task<T> AdministerAsync<T>(ServerManagementTests.Minecraft server, Func<IServerAdministrationService, Task<T>> action)
    {
        await using var scope = server.Host.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IServerAdministrationService>());
    }

    private static async Task<T> ScopedAsync<TService, T>(ServerManagementTests.Minecraft server, Func<TService, Task<T>> action)
        where TService : notnull
    {
        await using var scope = server.Host.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    [Fact]
    public async Task KickingAndMessagesBecomeOneValidatedConsoleCommand()
    {
        await using var server = await CreateAsync();
        server.Runtime.OnExec = ServerManagementTests.Console(new Dictionary<string, string>
        {
            ["kick Steve Be nice"] = "Kicked Steve: Be nice",
            ["kick Ghost"] = "No player was found",
            ["say Restart soon"] = ""
        });
        var owner = ServerLifecycleHost.Owner;

        var kicked = await AdministerAsync(server, service => service.KickAsync(owner, server.ServerId, new KickPlayerRequest("Steve", " Be nice "), default));
        Assert.True(kicked.Succeeded);
        Assert.Equal("kick Steve Be nice", kicked.Command);
        Assert.Equal(["rcon-cli", "--", "kick Steve Be nice"], server.Runtime.Commands.Last().Arguments);

        var missing = await AdministerAsync(server, service => service.KickAsync(owner, server.ServerId, new KickPlayerRequest("Ghost", null), default));
        Assert.False(missing.Succeeded);
        Assert.Equal("No player was found", missing.Message);

        var broadcast = await AdministerAsync(server, service => service.SendMessageAsync(owner, server.ServerId, new SendMessageRequest(null, "Restart soon"), default));
        Assert.Null(broadcast.Succeeded);

        // Names and messages are validated before anything reaches the server.
        var commands = server.Runtime.Commands.Count;
        foreach (var (player, message) in new[] { ("Steve; op me", "x"), ("Steve", "line\nbreak"), ("Steve", new string('a', 201)) })
        {
            await Assert.ThrowsAsync<ServerRequestException>(() => AdministerAsync(server, service =>
                service.KickAsync(owner, server.ServerId, new KickPlayerRequest(player, message), default)));
        }

        Assert.Equal(commands, server.Runtime.Commands.Count);

        // Another owner's server is a missing server.
        var foreign = await Assert.ThrowsAsync<ServerRequestException>(() => AdministerAsync(server, service =>
            service.KickAsync(ServerLifecycleHost.OtherOwner, server.ServerId, new KickPlayerRequest("Steve", null), default)));
        Assert.Equal(ServerRequestFailureKind.NotFound, foreign.Kind);
    }

    [Fact]
    public async Task WhitelistAndOperatorsAreReadAndChangedThroughTheAdapter()
    {
        await using var server = await CreateAsync();
        server.Runtime.OnExec = arguments => arguments switch
        {
            ["cat", "/data/ops.json"] => new ContainerCommandResult(0, """[{"uuid":"u","name":"Alex","level":4},{"name":"bad name!"}]""", false),
            ["rcon-cli", "--", "whitelist list"] => new ContainerCommandResult(0, "There are 2 whitelisted player(s): Steve, Alex", false),
            ["rcon-cli", "--", "whitelist add Notch"] => new ContainerCommandResult(0, "Added Notch to the whitelist", false),
            ["rcon-cli", "--", "op Notch"] => new ContainerCommandResult(0, "Made Notch a server operator", false),
            _ => null
        };
        var owner = ServerLifecycleHost.Owner;

        var whitelist = await AdministerAsync(server, service => service.GetWhitelistAsync(owner, server.ServerId, default));
        Assert.Equal(["Steve", "Alex"], whitelist.Players);
        Assert.Null(whitelist.Message);
        var added = await AdministerAsync(server, service =>
            service.ChangeWhitelistAsync(owner, server.ServerId, new WhitelistChangeRequest(WhitelistAction.Add, "Notch"), default));
        Assert.True(added.Succeeded);

        var operators = await AdministerAsync(server, service => service.GetOperatorsAsync(owner, server.ServerId, default));
        var alex = Assert.Single(operators.Operators);
        Assert.Equal(("Alex", 4), (alex.Name, alex.Level));
        var granted = await AdministerAsync(server, service =>
            service.ChangeOperatorAsync(owner, server.ServerId, new OperatorChangeRequest(OperatorAction.Grant, "Notch"), default));
        Assert.True(granted.Succeeded);
        Assert.Equal("op Notch", granted.Command);
    }

    [Fact]
    public async Task UndeclaredAdministrationFeaturesAreExplainedAndRejected()
    {
        await using var server = await CreateAsync(features: ServerManagementTests.VanillaFeatures);
        var owner = ServerLifecycleHost.Owner;

        var whitelist = await AdministerAsync(server, service => service.GetWhitelistAsync(owner, server.ServerId, default));
        Assert.Equal(FeatureAvailability.Unsupported, whitelist.Feature.Availability);
        Assert.Empty(whitelist.Players);
        var logs = await AdministerAsync(server, service => service.GetLogAsync(owner, server.ServerId, 100, default));
        Assert.Equal(FeatureAvailability.Unsupported, logs.Feature.Availability);

        var rejected = await Assert.ThrowsAsync<ServerRequestException>(() => AdministerAsync(server, service =>
            service.KickAsync(owner, server.ServerId, new KickPlayerRequest("Steve", null), default)));
        Assert.Equal("feature_unavailable", rejected.ErrorCode);
        Assert.Empty(server.Runtime.Commands);
    }

    [Fact]
    public async Task TheServerLogIsReadSanitizedAndBounded()
    {
        await using var server = await CreateAsync();
        server.Runtime.LogText = "\u001b[32m[12:00:00 INFO]: Done (3.2s)!\u001b[0m\r\n[12:00:01 INFO]: Steve joined the game\n";

        var log = await AdministerAsync(server, service => service.GetLogAsync(ServerLifecycleHost.Owner, server.ServerId, 1, default));
        Assert.Equal(["[12:00:01 INFO]: Steve joined the game"], log.Lines);

        var all = await AdministerAsync(server, service => service.GetLogAsync(ServerLifecycleHost.Owner, server.ServerId, 10, default));
        Assert.Equal("[12:00:00 INFO]: Done (3.2s)!", all.Lines[0]);

        await Assert.ThrowsAsync<ServerRequestException>(() => AdministerAsync(server, service =>
            service.GetLogAsync(ServerLifecycleHost.Owner, server.ServerId, 0, default)));
    }

    [Fact]
    public async Task ContentListingsAreBoundedAndReportTimeoutsSeparatelyFromCancellation()
    {
        await using var server = await CreateAsync(
            running: false,
            settings: new Dictionary<string, string?> { ["ServerLifecycle:ContentListingTimeout"] = "00:00:00.300" });
        server.Runtime.BeforeUtility = token => Task.Delay(TimeSpan.FromSeconds(30), token);

        // The listing deadline expires: a clear error, not an exception.
        var worlds = await server.ContentAsync(service => service.GetWorldsAsync(ServerLifecycleHost.Owner, server.ServerId, default));
        Assert.Empty(worlds.Worlds);
        Assert.Contains("took too long", worlds.ListingError);

        // The caller goes away: genuine cancellation propagates.
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => server.ContentAsync(service =>
            service.GetWorldsAsync(ServerLifecycleHost.Owner, server.ServerId, cancellation.Token)));

        // A failing command is a failure, not a timeout.
        server.Runtime.BeforeUtility = null;
        server.Runtime.OnExec = arguments => arguments[0] == "find" ? new ContainerCommandResult(2, "", false) : null;
        var failed = await server.ContentAsync(service => service.GetWorldsAsync(ServerLifecycleHost.Owner, server.ServerId, default));
        Assert.Contains("could not be read", failed.ListingError);
    }

    [Fact]
    public async Task TerminalsRunTheConfiguredShellAsANonRootUserAndStreamOutput()
    {
        await using var server = await CreateAsync();
        var session = await ScopedAsync<IServerTerminalService, ServerTerminalSession>(server, service =>
            service.OpenAsync(ServerLifecycleHost.Owner, server.ServerId, TerminalSize.Default, default));

        var (service, arguments, user, process) = Assert.Single(server.Runtime.ExecSessions);
        Assert.Equal("minecraft", service);
        Assert.Equal(new ServerSessionOptions().TerminalShell, arguments);
        Assert.Equal("1000:1000", user);
        Assert.Equal([TerminalSize.Default], process.Sizes);

        var received = new List<ServerSessionServerMessage>();
        var gotOutput = new TaskCompletionSource();
        ServerSessionSink sink = (message, _) =>
        {
            lock (received)
            {
                received.Add(message);
                if (string.Concat(received.Select(item => item.Data)).Contains("ls\n$ "))
                {
                    gotOutput.TrySetResult();
                }
            }

            return Task.CompletedTask;
        };
        await session.AttachAsync(sink, default);
        await session.WriteAsync("ls\n", default);
        await gotOutput.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(ServerSessionEvent.Ready, received[0].Event);
        Assert.Equal(session.Id.ToString(), received[0].SessionId);
        Assert.Equal(["ls\n"], process.Inputs);

        // Terminal output is passed through raw for the browser's terminal emulator.
        process.Emit("\u001b[2J\u001b[1;1Hnano\u001b[7m GNU nano \u001b[0m");
        await WaitUntilAsync(() => received.Any(item => item.Data?.Contains("\u001b[7m GNU nano") == true));

        // Window sizes reach the pseudo-terminal; invalid sizes never do.
        await session.ResizeAsync(new TerminalSize(132, 43), default);
        Assert.Equal(new TerminalSize(132, 43), process.Sizes.Last());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => session.ResizeAsync(new TerminalSize(9999, 1), default));

        // A reconnect gets the buffered output replayed.
        await session.DetachAsync(sink);
        var replayed = new List<ServerSessionServerMessage>();
        var resumed = await ScopedAsync<IServerTerminalService, ServerTerminalSession?>(server, terminals =>
            terminals.ResumeAsync(ServerLifecycleHost.Owner, server.ServerId, session.Id, default));
        Assert.Same(session, resumed);
        await session.AttachAsync((message, _) => { replayed.Add(message); return Task.CompletedTask; }, default);
        Assert.Contains("ls\n$ ", replayed.Single(item => item.Event == ServerSessionEvent.Output).Data);

        // Another owner can neither resume nor open it.
        Assert.Null(await ScopedAsync<IServerTerminalService, ServerTerminalSession?>(server, terminals =>
            terminals.ResumeAsync(ServerLifecycleHost.OtherOwner, server.ServerId, session.Id, default)));

        await session.TerminateAsync();
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(process.Disposed);
        Assert.Equal("terminated", replayed.Last().Code);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition was not met in time.");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task TerminalsEndWhenTheOwnerLosesTheServerAndRejectInvalidSizes()
    {
        await using var server = await CreateAsync();
        var invalid = await Assert.ThrowsAsync<ServerRequestException>(() =>
            ScopedAsync<IServerTerminalService, ServerTerminalSession>(server, service =>
                service.OpenAsync(ServerLifecycleHost.Owner, server.ServerId, new TerminalSize(1, 0), default)));
        Assert.Equal("terminal_size_invalid", invalid.ErrorCode);
        Assert.Empty(server.Runtime.ExecSessions);

        var session = await ScopedAsync<IServerTerminalService, ServerTerminalSession>(server, service =>
            service.OpenAsync(ServerLifecycleHost.Owner, server.ServerId, TerminalSize.Default, default));
        var messages = new List<ServerSessionServerMessage>();
        await session.AttachAsync((message, _) => { messages.Add(message); return Task.CompletedTask; }, default);
        Assert.True(await ScopedAsync<IServerTerminalService, bool>(server, service =>
            service.AuthorizeAsync(ServerLifecycleHost.Owner, session, default)));

        // Another user can never keep someone else's session alive.
        Assert.False(await ScopedAsync<IServerTerminalService, bool>(server, service =>
            service.AuthorizeAsync(ServerLifecycleHost.OtherOwner, session, default)));
        await session.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("unauthorized", messages.Last().Code);
        Assert.True(server.Runtime.ExecSessions.Single().Process.Disposed);

        // A stopped server ends the next authorization check as well.
        var second = await ScopedAsync<IServerTerminalService, ServerTerminalSession>(server, service =>
            service.OpenAsync(ServerLifecycleHost.Owner, server.ServerId, TerminalSize.Default, default));
        await server.RunAsync(service => service.RequestShutdownAsync(
            ServerLifecycleHost.Owner, server.ServerId, ServerOperationType.Stop, new ServerShutdownRequest(), default));
        Assert.False(await ScopedAsync<IServerTerminalService, bool>(server, service =>
            service.AuthorizeAsync(ServerLifecycleHost.Owner, second, default)));
        Assert.True(second.HasEnded);
    }

    [Fact]
    public async Task TerminalsAreIndependentOfTheGameAdapterButNeedARunningRuntime()
    {
        // A version without any adapter still gets the platform terminal.
        await using var host = ServerLifecycleHost.Create();
        var accepted = await host.CreateRunningServerAsync(await host.PublishVersionAsync());
        await using (var scope = host.CreateScope())
        {
            var session = await scope.ServiceProvider.GetRequiredService<IServerTerminalService>()
                .OpenAsync(ServerLifecycleHost.Owner, accepted.ServerId, TerminalSize.Default, default);
            Assert.Equal("game", session.Service);
            await session.TerminateAsync();
        }

        await using var stopped = await CreateAsync(running: false);
        var exception = await Assert.ThrowsAsync<ServerRequestException>(() =>
            ScopedAsync<IServerTerminalService, ServerTerminalSession>(stopped, service =>
                service.OpenAsync(ServerLifecycleHost.Owner, stopped.ServerId, TerminalSize.Default, default)));
        Assert.Equal("runtime_unavailable", exception.ErrorCode);
        Assert.Empty(stopped.Runtime.ExecSessions);
    }

    [Fact]
    public async Task TerminalSessionsAreLimitedPerServer()
    {
        await using var server = await CreateAsync(settings: new Dictionary<string, string?>
        {
            ["ServerSessions:MaxTerminalSessionsPerServer"] = "1"
        });
        var first = await ScopedAsync<IServerTerminalService, ServerTerminalSession>(server, service =>
            service.OpenAsync(ServerLifecycleHost.Owner, server.ServerId, TerminalSize.Default, default));

        var rejected = await Assert.ThrowsAsync<ServerRequestException>(() =>
            ScopedAsync<IServerTerminalService, ServerTerminalSession>(server, service =>
                service.OpenAsync(ServerLifecycleHost.Owner, server.ServerId, TerminalSize.Default, default)));
        Assert.Equal("session_limit_reached", rejected.ErrorCode);

        await first.TerminateAsync();
        await first.Completion;
        var second = await ScopedAsync<IServerTerminalService, ServerTerminalSession>(server, service =>
            service.OpenAsync(ServerLifecycleHost.Owner, server.ServerId, TerminalSize.Default, default));
        await second.TerminateAsync();
    }

    [Fact]
    public async Task IdleTerminalsEndAndKillTheirShell()
    {
        await using var server = await CreateAsync(settings: new Dictionary<string, string?>
        {
            ["ServerSessions:TerminalIdleTimeout"] = "00:00:01"
        });
        var session = await ScopedAsync<IServerTerminalService, ServerTerminalSession>(server, service =>
            service.OpenAsync(ServerLifecycleHost.Owner, server.ServerId, TerminalSize.Default, default));
        var messages = new List<ServerSessionServerMessage>();
        await session.AttachAsync((message, _) => { messages.Add(message); return Task.CompletedTask; }, default);

        await session.Completion.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal("idle", messages.Last().Code);
        Assert.True(server.Runtime.ExecSessions.Single().Process.Disposed);
    }

    [Fact]
    public async Task GameConsoleSessionsRequireTheFeatureAndStreamTheLogWhenVerified()
    {
        await using var server = await CreateAsync();
        server.Runtime.LogText = "[INFO]: Done\n";
        server.Runtime.OnExec = ServerManagementTests.Console(new Dictionary<string, string> { ["say hi"] = "" });

        var connection = await ScopedAsync<IServerConsoleService, ServerConsoleConnection>(server, service =>
            service.OpenAsync(ServerLifecycleHost.Owner, server.ServerId, default));
        await using (connection.LogStream)
        {
            Assert.NotNull(connection.LogStream);
            var result = await ScopedAsync<IServerConsoleService, ConsoleCommandResultDto>(server, service =>
                service.ExecuteAsync(ServerLifecycleHost.Owner, server.ServerId, "say hi", default));
            Assert.Equal("say hi", result.Command);
            var reserved = await Assert.ThrowsAsync<ServerRequestException>(() =>
                ScopedAsync<IServerConsoleService, ConsoleCommandResultDto>(server, service =>
                    service.ExecuteAsync(ServerLifecycleHost.Owner, server.ServerId, "stop", default)));
            Assert.Equal("command_reserved", reserved.ErrorCode);
        }

        // Without a verified log, commands still work but nothing is streamed.
        await using var unlogged = await CreateAsync(features: ServerManagementTests.VanillaFeatures);
        var plain = await ScopedAsync<IServerConsoleService, ServerConsoleConnection>(unlogged, service =>
            service.OpenAsync(ServerLifecycleHost.Owner, unlogged.ServerId, default));
        Assert.Null(plain.LogStream);
        Assert.NotNull(plain.LogUnavailableReason);

        // Without the console feature, no session opens.
        await using var withoutConsole = await CreateAsync(features: ["player-count"]);
        var exception = await Assert.ThrowsAsync<ServerRequestException>(() =>
            ScopedAsync<IServerConsoleService, ServerConsoleConnection>(withoutConsole, service =>
                service.OpenAsync(ServerLifecycleHost.Owner, withoutConsole.ServerId, default)));
        Assert.Equal("feature_unavailable", exception.ErrorCode);
    }

    [Fact]
    public async Task GameConsoleCommandsAreRateLimitedPerUser()
    {
        await using var server = await CreateAsync(settings: new Dictionary<string, string?>
        {
            ["ServerSessions:MaxConsoleCommandsPerMinute"] = "2"
        });
        server.Runtime.OnExec = ServerManagementTests.Console([]);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            await ScopedAsync<IServerConsoleService, ConsoleCommandResultDto>(server, service =>
                service.ExecuteAsync(ServerLifecycleHost.Owner, server.ServerId, "list", default));
        }

        var limited = await Assert.ThrowsAsync<ServerRequestException>(() =>
            ScopedAsync<IServerConsoleService, ConsoleCommandResultDto>(server, service =>
                service.ExecuteAsync(ServerLifecycleHost.Owner, server.ServerId, "list", default)));
        Assert.Equal("rate_limited", limited.ErrorCode);
    }
}
