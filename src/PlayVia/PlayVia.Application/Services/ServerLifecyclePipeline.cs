using System.Text.Json;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Validations;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// Executes one persisted server operation as an ordered pipeline modelled on
// VersionUploadPipeline: every stage is reported before its work begins, a
// stage counts as completed only when the next one is entered, expected
// failures carry a stable code and a safe message, and cleanup problems are
// added as issues instead of replacing the primary error.
//
// Consistency: runtime work cannot share a transaction with the database. The
// claim (Pending -> Running) is atomic, so a repeated dispatch never repeats
// side effects; every runtime observation is persisted as soon as it is made;
// and a failed Create removes whatever it created, which the deterministic
// deployment name makes possible even after a crash.
public sealed partial class ServerLifecyclePipeline(
    IServerLifecycleRepository repository,
    IServerOperationProgressReporter reporter,
    IDeploymentStrategyResolver strategies,
    ServerConfigurationResolver configurationResolver,
    IGameMonitorRegistry monitorRegistry,
    IGameAdapterRegistry adapters,
    IServerBackupService backups,
    IServerUploadStore uploads,
    ServerLifecycleOptions options,
    TimeProvider timeProvider,
    ILogger<ServerLifecyclePipeline> logger) : IServerLifecyclePipeline
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task ExecuteAsync(Guid operationId, CancellationToken cancellationToken)
    {
        var claim = await repository.ClaimAsync(operationId, timeProvider.GetUtcNow(), cancellationToken);
        switch (claim.Outcome)
        {
            case ClaimOutcome.Claimed:
                break;
            case ClaimOutcome.AlreadyRunning:
                // Another executor owns it, or one was interrupted. Either way
                // its side effects are never repeated here; the recovery job
                // finishes operations that exceed their execution time.
                logger.LogWarning("Server operation {OperationId} is already running; not executing it again.", operationId);
                return;
            default:
                logger.LogInformation(
                    "Server operation {OperationId} is {Outcome}; nothing to execute.", operationId, claim.Outcome);
                return;
        }

        var execution = claim.Execution!;
        var run = new OperationRun(execution);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = execution.OperationId,
            ["CorrelationId"] = execution.CorrelationId,
            ["ServerId"] = execution.ServerInstanceId
        });

        using var timeout = new CancellationTokenSource(options.OperationTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            var result = await (execution.Type switch
            {
                ServerOperationType.Create => WithoutResult(CreateAsync(run, linked.Token)),
                ServerOperationType.Start => WithoutResult(StartAsync(run, linked.Token)),
                ServerOperationType.Stop => StopAsync(run, linked.Token),
                ServerOperationType.Restart => RestartAsync(run, linked.Token),
                ServerOperationType.Delete => WithoutResult(DeleteAsync(run, linked.Token)),
                ServerOperationType.UpdateConfiguration => UpdateConfigurationAsync(run, linked.Token),
                ServerOperationType.ManageMods => ManageModsAsync(run, linked.Token),
                ServerOperationType.ManageWorlds => ManageWorldsAsync(run, linked.Token),
                ServerOperationType.UpdateMotd => UpdateMotdAsync(run, linked.Token),
                ServerOperationType.StartMaintenance => WithoutResult(StartMaintenanceAsync(run, linked.Token)),
                ServerOperationType.StopMaintenance => WithoutResult(StopMaintenanceAsync(run, linked.Token)),
                _ => throw new LifecycleStepException(
                    "operation_not_supported", "This operation is not supported.")
            });

            await TryAsync(
                () => reporter.ReportSucceededAsync(execution.OperationId, WithNotes(result, run.Notes), CancellationToken.None),
                run,
                "report success");
        }
        catch (OwnerCancelledException exception)
        {
            // Acknowledged before anything irreversible: the runtime is unchanged.
            await FailAsync(run, "operation_cancelled", exception.Message, [], cancelled: true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await FailAsync(run, "operation_cancelled", "The operation was cancelled before it finished.", [], cancelled: true);
            throw;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            await FailAsync(
                run,
                "operation_timed_out",
                $"The operation did not finish within {(int)options.OperationTimeout.TotalMinutes} minutes.",
                [],
                cancelled: false);
        }
        catch (LifecycleStepException exception)
        {
            await FailAsync(run, exception.ErrorCode, exception.Message, exception.Issues, cancelled: false);
        }
        catch (DeploymentException exception)
        {
            var (code, message) = Classify(exception);
            await FailAsync(run, code, message, exception.Issues, cancelled: false);
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Server operation {OperationId} failed unexpectedly at {Stage}.",
                execution.OperationId,
                run.Stage);
            await FailAsync(
                run,
                "lifecycle_internal_error",
                "The operation failed because of an internal error. Try again later.",
                [],
                cancelled: false);
        }
    }

    public async Task RecoverAsync(Guid operationId, CancellationToken cancellationToken)
    {
        var execution = await repository.GetExecutionAsync(operationId, cancellationToken);
        if (execution is null)
        {
            return;
        }

        var run = new OperationRun(execution) { Stage = execution.Stage, ResourcesMayExist = true };
        await FailAsync(
            run,
            "operation_interrupted",
            "The operation was interrupted before it finished. The server's state was checked again; you can retry the action.",
            [],
            cancelled: false);
    }

    private async Task CreateAsync(OperationRun run, CancellationToken cancellationToken)
    {
        var execution = run.Execution;

        // Stage 1 - the request is re-validated: the version may have changed state.
        await EnterAsync(run, ServerOperationStage.ValidatingRequest, cancellationToken);
        if (strategies.GetUnavailableReason(execution.HostingMode) is { } unavailable)
        {
            throw new LifecycleStepException("hosting_mode_unavailable", unavailable);
        }

        var configuration = ServerRequestValidator.DeserializeConfiguration(execution.ConfigurationJson);
        var resolution = configurationResolver.Resolve(execution.UserManifestJson, configuration);
        Require("configuration_invalid", "The server configuration is invalid.", resolution.Issues);

        // Stage 2 - the exact pinned version, never "latest".
        await EnterAsync(run, ServerOperationStage.ResolvingVersion, cancellationToken);
        var resolved = ParseResolvedManifest(execution.ResolvedManifestJson)
            ?? throw new LifecycleStepException(
                "version_unavailable",
                "The selected server definition version cannot be deployed. Choose another version.");
        if (execution.Files.Count == 0)
        {
            throw new LifecycleStepException(
                "artifacts_unavailable",
                "This server definition version has no package files. Choose another version.");
        }

        var strategy = strategies.Resolve(execution.HostingMode);
        var readiness = ResolveReadiness(execution);

        // Stages 3-5 - the strategy reports artifacts, configuration and container creation.
        await repository.RecordRuntimeAsync(
            execution.ServerInstanceId, ServerRuntimeState.Provisioning, timeProvider.GetUtcNow(), cancellationToken);
        run.ResourcesMayExist = true;
        var handle = await strategy.CreateAsync(
            new ServerDeploymentContext(
                execution.ServerInstanceId,
                execution.OperationId,
                execution.HostingMode,
                resolved,
                execution.Files,
                resolution.TokenValues,
                readiness),
            (stage, token) => EnterAsync(run, stage, token),
            cancellationToken);
        await repository.RecordRuntimeAsync(
            execution.ServerInstanceId, ServerRuntimeState.Stopped, timeProvider.GetUtcNow(), cancellationToken, handle);

        // Stages 6-7 - start and verify, as for a Start operation.
        var reference = Reference(execution, handle.RuntimeId, readiness);
        await StartAndVerifyAsync(run, strategy, reference, cancellationToken);
    }

    private async Task StartAsync(OperationRun run, CancellationToken cancellationToken)
    {
        var (strategy, reference, _) = await ValidateExistingAsync(run, cancellationToken);
        await StartAndVerifyAsync(run, strategy, reference, cancellationToken);
    }

    // The game stays stopped; its container runs with the server's storage
    // and an idle process, for the terminal and the file manager.
    private async Task StartMaintenanceAsync(OperationRun run, CancellationToken cancellationToken)
    {
        var (strategy, reference, observation) = await ValidateExistingAsync(run, cancellationToken);
        if (observation.AnyRunning)
        {
            throw new LifecycleStepException(
                "server_not_stopped", ServerLifecycleMessages.Rejection("server_not_stopped"));
        }

        await EnterAsync(run, ServerOperationStage.StartingServer, cancellationToken);
        await strategy.StartMaintenanceAsync(reference, cancellationToken);
        await repository.RecordMaintenanceAsync(reference.ServerInstanceId, timeProvider.GetUtcNow(), cancellationToken);
    }

    private async Task StopMaintenanceAsync(OperationRun run, CancellationToken cancellationToken)
    {
        var (strategy, reference, _) = await ValidateExistingAsync(run, cancellationToken);
        await EnterAsync(run, ServerOperationStage.StoppingServer, cancellationToken);
        await strategy.StopMaintenanceAsync(reference, cancellationToken);
        await repository.RecordMaintenanceAsync(reference.ServerInstanceId, null, cancellationToken);
    }

    private static async Task<string?> WithoutResult(Task task)
    {
        await task;
        return null;
    }

    private async Task StartAndVerifyAsync(
        OperationRun run,
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        CancellationToken cancellationToken)
    {
        await EnterAsync(run, ServerOperationStage.StartingServer, cancellationToken);
        await repository.RecordRuntimeAsync(
            reference.ServerInstanceId, ServerRuntimeState.Starting, timeProvider.GetUtcNow(), cancellationToken);
        // Starting the game ends maintenance mode (the strategy removes its container).
        await strategy.StartAsync(reference, cancellationToken);
        if (run.Execution.MaintenanceSince is not null)
        {
            await repository.RecordMaintenanceAsync(reference.ServerInstanceId, null, cancellationToken);
        }

        await EnterAsync(run, ServerOperationStage.VerifyingRuntime, cancellationToken);
        string? exited;
        try
        {
            await strategy.WaitUntilReadyAsync(reference, options.ReadinessTimeout, cancellationToken);
            exited = null;
        }
        catch (DeploymentException exception) when (exception.Kind == DeploymentFailureKind.Exited)
        {
            exited = exception.Message;
        }
        catch (DeploymentException exception) when (exception.Kind == DeploymentFailureKind.NotReady)
        {
            // Readiness may give up for another reason (for example a probe
            // that failed while the container was going down); when the game
            // is not running at all, that is the failure to report.
            if (await ExitedServiceAsync(strategy, reference, cancellationToken) is not { } stopped)
            {
                throw;
            }

            logger.LogInformation(exception, "Server {ServerId} was not ready and its game had stopped.", reference.ServerInstanceId);
            exited = stopped.ExitCode is { } code
                ? $"The server stopped while starting (exit code {code})."
                : "The server stopped while starting.";
        }

        if (exited is not null)
        {
            // The game ended by itself (for example a mod it refused to load):
            // the end of its log says why.
            var excerpt = await StartupLogExcerptAsync(strategy, reference, run.Execution, cancellationToken);
            throw new LifecycleStepException(
                "server_exited",
                exited + (excerpt.Count > 0
                    ? " The last lines of its log are below."
                    : " Its log could not be read; open the server log or the file manager to find the cause."),
                excerpt);
        }

        await repository.RecordRuntimeAsync(
            reference.ServerInstanceId, ServerRuntimeState.Running, timeProvider.GetUtcNow(), cancellationToken);
    }

    // The readiness service when its container has exited; null otherwise
    // or when the runtime cannot be inspected.
    private async Task<ServerServiceObservation?> ExitedServiceAsync(
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        CancellationToken cancellationToken)
    {
        if (reference.Readiness.Service is not { } service)
        {
            return null;
        }

        try
        {
            var observation = await strategy.InspectAsync(reference, includeResourceUsage: false, cancellationToken);
            return observation.Services.FirstOrDefault(item => item.Service == service && item.State is "exited" or "dead");
        }
        catch (DeploymentException)
        {
            return null;
        }
    }

    private const int StartupLogLines = 15;

    // The last meaningful lines of the readiness service's log (stack frames
    // and blank lines left out), sanitized; empty when it cannot be read.
    private async Task<IReadOnlyList<ServerIssue>> StartupLogExcerptAsync(
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        ServerOperationExecution execution,
        CancellationToken cancellationToken)
    {
        if (reference.Readiness.Service is not { } service)
        {
            return [];
        }

        try
        {
            var text = await strategy.ReadLogsAsync(reference, service, 200, options.FileCommandTimeout, cancellationToken);
            var game = execution.AdapterConfigurationJson is { } json && Adapters.AdapterConfigurationKey.Of(json) is { } key
                ? adapters.Find(key)
                : null;
            return ConsoleOutputSanitizer.Sanitize(text, 64 * 1024, game)
                .Split('\n')
                .Select(line => line.TrimEnd())
                .Where(line => line.Trim().Length > 0 &&
                               !StackFramePattern().IsMatch(line))
                .TakeLast(StartupLogLines)
                .Select(line => new ServerIssue("server_log", line.Length > 300 ? line[..300] + "…" : line))
                .ToArray();
        }
        catch (DeploymentException exception)
        {
            logger.LogInformation(exception, "The log of server {ServerId} could not be read after it stopped.", reference.ServerInstanceId);
            return [];
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*(at\s|\.\.\.\s\d+\s(more|common frames))")]
    private static partial System.Text.RegularExpressions.Regex StackFramePattern();

    private async Task<string?> StopAsync(OperationRun run, CancellationToken cancellationToken)
    {
        var (strategy, reference, _) = await ValidateExistingAsync(run, cancellationToken);
        var payload = ServerOperationPayload.Parse(run.Execution.PayloadJson);
        var warnings = await WarnPlayersAsync(run, strategy, reference, payload, "stop", cancellationToken);
        var mode = payload.Mode ?? ShutdownMode.Graceful;
        await StopRuntimeAsync(run, strategy, reference, mode, cancellationToken);

        // Shutdown is confirmed by observation, never assumed from the request.
        await EnterAsync(run, ServerOperationStage.VerifyingRuntime, cancellationToken);
        NoteForcedStop(run, mode, await ConfirmStoppedAsync(strategy, reference, cancellationToken));
        return warnings;
    }

    private async Task<string?> RestartAsync(OperationRun run, CancellationToken cancellationToken)
    {
        var (strategy, reference, _) = await ValidateExistingAsync(run, cancellationToken);
        var payload = ServerOperationPayload.Parse(run.Execution.PayloadJson);
        var warnings = await WarnPlayersAsync(run, strategy, reference, payload, "restart", cancellationToken);
        var mode = payload.Mode ?? ShutdownMode.Graceful;
        await StopRuntimeAsync(run, strategy, reference, mode, cancellationToken);
        NoteForcedStop(run, mode, await ConfirmStoppedAsync(strategy, reference, cancellationToken));
        // The same deployment starts again, so the same named volumes are attached.
        await StartAndVerifyAsync(run, strategy, reference, cancellationToken);
        return warnings;
    }

    private async Task StopRuntimeAsync(
        OperationRun run,
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        ShutdownMode mode,
        CancellationToken cancellationToken)
    {
        await EnterAsync(run, ServerOperationStage.StoppingServer, cancellationToken);
        await repository.RecordRuntimeAsync(
            reference.ServerInstanceId, ServerRuntimeState.Stopping, timeProvider.GetUtcNow(), cancellationToken);
        await strategy.StopAsync(reference, mode, options.GracefulStopTimeout, cancellationToken);
    }

    private async Task<ServerRuntimeObservation> ConfirmStoppedAsync(
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        CancellationToken cancellationToken)
    {
        var observation = await strategy.InspectAsync(reference, includeResourceUsage: false, cancellationToken);
        if (observation.AnyRunning)
        {
            throw new DeploymentException(
                DeploymentFailureKind.StopFailed,
                "The server is still running after the stop request. Try stopping it again.");
        }

        await repository.RecordRuntimeAsync(
            reference.ServerInstanceId, ServerRuntimeState.Stopped, timeProvider.GetUtcNow(), cancellationToken);
        return observation;
    }

    // A graceful stop that ran out of time ends with the runtime killing the
    // process; that is reported, never presented as a clean shutdown.
    private void NoteForcedStop(OperationRun run, ShutdownMode mode, ServerRuntimeObservation observation)
    {
        if (mode == ShutdownMode.Graceful &&
            observation.Services.Any(service => service.ExitCode == ServerServiceObservation.KilledExitCode))
        {
            logger.LogWarning(
                "Server {ServerId} did not stop within its grace period and was killed.", run.Execution.ServerInstanceId);
            run.Notes.Add(
                $"The server did not shut down within {(int)options.GracefulStopTimeout.TotalSeconds} seconds and was " +
                "forced to stop. Progress made shortly before the stop may not have been saved.");
        }
    }

    // Stops a running server before a change to its files or container and
    // reports the stage either way, so the step list stays truthful. The
    // owner's restart choice decides the shutdown mode; a requested countdown
    // runs before anything else changes.
    private async Task StopForChangeAsync(
        OperationRun run,
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        bool wasRunning,
        CancellationToken cancellationToken)
    {
        await EnterAsync(run, ServerOperationStage.StoppingServer, cancellationToken);
        if (!wasRunning)
        {
            return;
        }

        var mode = ServerOperationPayload.Parse(run.Execution.PayloadJson).Mode ?? ShutdownMode.Graceful;
        await repository.RecordRuntimeAsync(
            reference.ServerInstanceId, ServerRuntimeState.Stopping, timeProvider.GetUtcNow(), cancellationToken);
        await strategy.StopAsync(reference, mode, options.GracefulStopTimeout, cancellationToken);
        NoteForcedStop(run, mode, await ConfirmStoppedAsync(strategy, reference, cancellationToken));
    }

    // The countdown of a change that restarts a running server.
    private Task<string?> WarnBeforeChangeAsync(
        OperationRun run,
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        bool wasRunning,
        CancellationToken cancellationToken) =>
        wasRunning
            ? WarnPlayersAsync(run, strategy, reference, ServerOperationPayload.Parse(run.Execution.PayloadJson), "restart", cancellationToken)
            : Task.FromResult<string?>(null);

    private async Task BackupIfRequestedAsync(
        OperationRun run,
        ServerOperationPayload payload,
        string reason,
        CancellationToken cancellationToken)
    {
        if (!payload.Backup)
        {
            return;
        }

        await EnterAsync(run, ServerOperationStage.CreatingBackup, cancellationToken);
        await backups.CreateAsync(run.Execution.ServerInstanceId, run.Execution.OperationId, reason, cancellationToken);
    }

    // Broadcasts an in-game countdown and checks for the owner's cancellation
    // until it ends. Nothing irreversible happens before the final check. The
    // backend owns the schedule: the execution time is persisted, so it stays
    // visible (and cancellable) whatever happens to the owner's browser. If
    // the first warning cannot be delivered, nothing is stopped: players
    // would otherwise lose the server without the promised warning.
    private async Task<string?> WarnPlayersAsync(
        OperationRun run,
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        ServerOperationPayload payload,
        string verb,
        CancellationToken cancellationToken)
    {
        if (!payload.WarnPlayers)
        {
            return null;
        }

        await EnterAsync(run, ServerOperationStage.WarningPlayers, cancellationToken);
        var execution = run.Execution;
        var adapter = RuntimeAdapter(execution);
        var service = adapter?.GetService(execution.AdapterConfigurationJson!);
        if (adapter is null || service is null ||
            execution.VerifiedFeatures?.Contains(Adapters.FeatureKeys.GameCommands) != true)
        {
            throw new LifecycleStepException(
                "countdown_unavailable",
                "This server cannot broadcast a countdown. Stop it without warning players instead.");
        }

        var total = options.ShutdownWarningDuration;
        var message = payload.WarningMessage;
        await reporter.ReportScheduleAsync(execution.OperationId, timeProvider.GetUtcNow() + total, cancellationToken);
        var marks = new Queue<double>(
            new[] { total.TotalSeconds, 300, 240, 180, 120, 60, 30, 10 }
                .Where(mark => mark <= total.TotalSeconds && mark > 0)
                .Distinct()
                .OrderDescending());
        var delivered = 0;
        var failed = 0;

        async Task<bool> BroadcastAsync(string text)
        {
            if (adapter.BroadcastCommand(execution.AdapterConfigurationJson!, text) is not { } arguments)
            {
                failed++;
                return false;
            }

            try
            {
                var result = await strategy.ExecuteAsync(reference, service, arguments, options.ConsoleCommandTimeout, cancellationToken);
                if (result.ExitCode == 0 && !result.TimedOut)
                {
                    delivered++;
                    return true;
                }
            }
            catch (DeploymentException exception)
            {
                logger.LogWarning(exception, "A countdown warning for server {ServerId} was not delivered.", execution.ServerInstanceId);
            }

            failed++;
            return false;
        }

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        while (true)
        {
            if (await repository.IsCancellationRequestedAsync(execution.OperationId, cancellationToken))
            {
                await BroadcastAsync($"The scheduled server {verb} was cancelled.");
                throw new OwnerCancelledException($"The scheduled {verb} was cancelled. The server keeps running.");
            }

            var remaining = total - System.Diagnostics.Stopwatch.GetElapsedTime(started);
            if (remaining <= TimeSpan.Zero)
            {
                break;
            }

            while (marks.Count > 0 && remaining.TotalSeconds <= marks.Peek() + 0.5)
            {
                var first = delivered + failed == 0;
                var sent = await BroadcastAsync(
                    ServerRestartValidation.WarningText(verb, Describe(TimeSpan.FromSeconds(marks.Dequeue())), message));
                if (first && !sent)
                {
                    await reporter.ReportScheduleAsync(execution.OperationId, null, CancellationToken.None);
                    throw new LifecycleStepException(
                        "countdown_warning_failed",
                        $"The warning could not be sent to the players, so the server was not {(verb == "stop" ? "stopped" : "restarted")}. " +
                        "It keeps running. Check the game console, or choose a shutdown without a warning.");
                }
            }

            await Task.Delay(remaining < TimeSpan.FromSeconds(2) ? remaining : TimeSpan.FromSeconds(2), cancellationToken);
        }

        if (await repository.IsCancellationRequestedAsync(execution.OperationId, cancellationToken))
        {
            throw new OwnerCancelledException($"The scheduled {verb} was cancelled. The server keeps running.");
        }

        await BroadcastAsync($"The server will {verb} now.");
        await reporter.ReportScheduleAsync(execution.OperationId, null, cancellationToken);
        if (failed > 0)
        {
            run.Notes.Add($"{failed} of {delivered + failed} countdown warnings could not be delivered to the players.");
        }

        return JsonSerializer.Serialize(new { countdownWarningsDelivered = delivered, countdownWarningsFailed = failed }, JsonOptions);
    }

    private static string Describe(TimeSpan time) =>
        time.TotalSeconds >= 60
            ? $"{(int)Math.Round(time.TotalMinutes)} minute{((int)Math.Round(time.TotalMinutes) == 1 ? "" : "s")}"
            : (int)Math.Round(time.TotalSeconds) <= 1
                ? "1 second"
                : $"{(int)Math.Round(time.TotalSeconds)} seconds";

    // Applies an accepted configuration revision: the container is recreated
    // from the pinned version with the new values and the same volumes.
    private async Task<string?> UpdateConfigurationAsync(OperationRun run, CancellationToken cancellationToken)
    {
        var execution = run.Execution;
        var payload = ServerOperationPayload.Parse(execution.PayloadJson);
        var (strategy, reference, observation) = await ValidateExistingAsync(run, cancellationToken);

        // A delayed operation never applies an older revision over a newer one.
        if (payload.ConfigurationRevision != execution.ConfigurationRevision ||
            payload.Configuration is not { ValueKind: JsonValueKind.Object } values)
        {
            throw new LifecycleStepException(
                "configuration_superseded",
                "A newer configuration change was accepted after this one, so this change was not applied.");
        }

        var configuration = ServerRequestValidator.DeserializeConfiguration(values.GetRawText());
        var resolution = configurationResolver.Resolve(execution.UserManifestJson, configuration);
        Require("configuration_invalid", "The server configuration is invalid.", resolution.Issues);
        var resolved = ParseResolvedManifest(execution.ResolvedManifestJson)
            ?? throw new LifecycleStepException(
                "version_unavailable",
                "This server's definition version can no longer be rendered. Contact its publisher.");

        var wasRunning = observation.AnyRunning;
        await WarnBeforeChangeAsync(run, strategy, reference, wasRunning, cancellationToken);
        await BackupIfRequestedAsync(
            run, payload, $"Before configuration revision {execution.ConfigurationRevision}", cancellationToken);
        await StopForChangeAsync(run, strategy, reference, wasRunning, cancellationToken);

        var handle = await strategy.ReconfigureAsync(
            new ServerDeploymentContext(
                execution.ServerInstanceId,
                execution.OperationId,
                execution.HostingMode,
                resolved,
                execution.Files,
                resolution.TokenValues,
                reference.Readiness),
            (stage, token) => EnterAsync(run, stage, token),
            cancellationToken);
        await repository.RecordRuntimeAsync(
            execution.ServerInstanceId, ServerRuntimeState.Stopped, timeProvider.GetUtcNow(), cancellationToken, handle);

        if (wasRunning)
        {
            await StartAndVerifyAsync(run, strategy, reference, cancellationToken);
        }

        return JsonSerializer.Serialize(
            new { appliedRevision = execution.ConfigurationRevision, restarted = wasRunning },
            JsonOptions);
    }

    private IGameRuntimeAdapter? RuntimeAdapter(ServerOperationExecution execution) =>
        execution.AdapterConfigurationJson is { } json &&
        Adapters.AdapterConfigurationKey.Of(json) is { } key
            ? adapters.Find(key) as IGameRuntimeAdapter
            : null;

    private async Task DeleteAsync(OperationRun run, CancellationToken cancellationToken)
    {
        var execution = run.Execution;
        await EnterAsync(run, ServerOperationStage.ValidatingRequest, cancellationToken);
        var reference = Reference(execution, execution.RuntimeId, ResolveReadiness(execution));
        var strategy = strategies.Resolve(execution.HostingMode);

        await EnterAsync(run, ServerOperationStage.RemovingResources, cancellationToken);
        await repository.RecordRuntimeAsync(
            execution.ServerInstanceId, ServerRuntimeState.Deleting, timeProvider.GetUtcNow(), cancellationToken);
        var provisioned = true;
        try
        {
            run.ResourcesMayExist = true;
            await strategy.DeleteAsync(reference, cancellationToken);
        }
        catch (DeploymentException exception) when (
            exception.Kind == DeploymentFailureKind.Unsupported && execution.RuntimeId is null)
        {
            // Nothing was ever provisioned for an unsupported hosting mode.
            provisioned = false;
            run.ResourcesMayExist = false;
        }

        await EnterAsync(run, ServerOperationStage.VerifyingRuntime, cancellationToken);
        if (provisioned)
        {
            var observation = await strategy.InspectAsync(reference, includeResourceUsage: false, cancellationToken);
            if (observation.Exists)
            {
                throw new DeploymentException(
                    DeploymentFailureKind.RemoveFailed,
                    "Some server resources still exist after removal. Try deleting the server again.");
            }
        }

        await repository.MarkDeletedAsync(execution.ServerInstanceId, timeProvider.GetUtcNow(), cancellationToken);
    }

    private async Task<(IDeploymentStrategy Strategy, ServerRuntimeReference Reference, ServerRuntimeObservation Observation)> ValidateExistingAsync(
        OperationRun run,
        CancellationToken cancellationToken)
    {
        var execution = run.Execution;
        await EnterAsync(run, ServerOperationStage.ValidatingRequest, cancellationToken);
        if (execution.RuntimeId is null)
        {
            throw new LifecycleStepException(
                "server_not_provisioned",
                "This server has no runtime resources. Delete it and create it again.");
        }

        var strategy = strategies.Resolve(execution.HostingMode);
        var reference = Reference(execution, execution.RuntimeId, ResolveReadiness(execution));
        // From here on a failure re-observes the runtime to record its real state.
        run.ResourcesMayExist = true;
        var observation = await strategy.InspectAsync(reference, includeResourceUsage: false, cancellationToken);
        if (!observation.Exists)
        {
            throw new LifecycleStepException(
                "server_resources_missing",
                "The server's container no longer exists. Delete the server and create it again.");
        }

        return (strategy, reference, observation);
    }

    // Records the failure and the state the runtime is actually in. Cleanup
    // problems are added as issues; they never replace the original error.
    private async Task FailAsync(
        OperationRun run,
        string errorCode,
        string message,
        IReadOnlyList<ServerIssue> issues,
        bool cancelled)
    {
        var execution = run.Execution;
        var allIssues = issues.ToList();
        using var cleanupTimeout = new CancellationTokenSource(options.CleanupTimeout);
        var token = cleanupTimeout.Token;

        IDeploymentStrategy? strategy = null;
        try
        {
            strategy = strategies.Resolve(execution.HostingMode);
        }
        catch (DeploymentException)
        {
            // No strategy means nothing could have been provisioned.
        }

        var reference = Reference(execution, execution.RuntimeId, SafeReadiness(execution));
        ServerRuntimeState? observed = null;
        var deleted = false;

        if (strategy is not null && run.ResourcesMayExist)
        {
            if (execution.Type == ServerOperationType.Create)
            {
                // A failed creation leaves nothing behind: remove what it created.
                try
                {
                    await strategy.DeleteAsync(reference, token);
                    await TryAsync(
                        () => repository.RecordRuntimeAsync(
                            execution.ServerInstanceId,
                            ServerRuntimeState.Failed,
                            timeProvider.GetUtcNow(),
                            CancellationToken.None,
                            clearHandle: true),
                        run,
                        "record failed creation");
                    observed = ServerRuntimeState.Failed;
                }
                catch (Exception exception)
                {
                    logger.LogError(
                        exception,
                        "Cleanup after failed creation {OperationId} of server {ServerId} failed.",
                        execution.OperationId,
                        execution.ServerInstanceId);
                    allIssues.Add(new ServerIssue(
                        "cleanup_failed",
                        "Some resources of the failed server could not be removed. Delete the server to retry the cleanup."));
                    observed = ServerRuntimeState.Failed;
                }
            }
            else
            {
                if (execution.Type == ServerOperationType.Start && errorCode is "server_not_ready" or "server_exited")
                {
                    // A server that never became ready is stopped rather than left half-started.
                    try
                    {
                        await strategy.StopAsync(reference, token);
                    }
                    catch (Exception exception)
                    {
                        logger.LogWarning(exception, "Stopping server {ServerId} after a failed start failed.", execution.ServerInstanceId);
                        allIssues.Add(new ServerIssue(
                            "cleanup_failed",
                            "The server could not be stopped after the failed start. Stop it manually before retrying."));
                    }
                }

                observed = await ObserveAsync(strategy, reference, execution, token);
                if (observed == ServerRuntimeState.Deleted)
                {
                    deleted = true;
                }
                else if (execution.Type == ServerOperationType.Start && observed == ServerRuntimeState.Stopped)
                {
                    // The runtime failure is established: starting did not succeed.
                    observed = ServerRuntimeState.Failed;
                }
            }
        }
        else if (execution.Type == ServerOperationType.Create)
        {
            observed = ServerRuntimeState.Failed;
        }

        if (deleted)
        {
            await TryAsync(
                () => repository.MarkDeletedAsync(execution.ServerInstanceId, timeProvider.GetUtcNow(), CancellationToken.None),
                run,
                "record deletion");
        }
        else if (observed is { } state)
        {
            await TryAsync(
                () => repository.RecordRuntimeAsync(
                    execution.ServerInstanceId, state, timeProvider.GetUtcNow(), CancellationToken.None),
                run,
                "record observed state");
        }

        logger.LogWarning(
            "Server operation {OperationId} ({Type}) failed at {Stage} with {ErrorCode}.",
            execution.OperationId,
            execution.Type,
            run.Stage,
            errorCode);

        await TryAsync(
            () => reporter.ReportFailedAsync(
                execution.OperationId,
                new ServerOperationFailure(run.Stage, errorCode, message, allIssues, cancelled),
                CancellationToken.None),
            run,
            "report failure");
    }

    // The actual runtime state after a failure; Unknown when it cannot be verified.
    private async Task<ServerRuntimeState> ObserveAsync(
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        ServerOperationExecution execution,
        CancellationToken cancellationToken)
    {
        try
        {
            var observation = await strategy.InspectAsync(reference, includeResourceUsage: false, cancellationToken);
            if (!observation.Exists)
            {
                return execution.Type == ServerOperationType.Delete
                    ? ServerRuntimeState.Deleted
                    : ServerRuntimeState.Failed;
            }

            if (execution.Type == ServerOperationType.Delete)
            {
                return ServerRuntimeState.Failed;
            }

            return observation.AnyRunning ? ServerRuntimeState.Running : ServerRuntimeState.Stopped;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "The state of server {ServerId} could not be observed.", execution.ServerInstanceId);
            return ServerRuntimeState.Unknown;
        }
    }

    private ServerReadiness ResolveReadiness(ServerOperationExecution execution)
    {
        var monitoring = monitorRegistry.Parse(execution.MonitoringConfigurationJson);
        if (!monitoring.IsValid)
        {
            logger.LogWarning(
                "The monitoring configuration of version {VersionId} is invalid; using the container readiness criterion.",
                execution.ServerDefinitionVersionId);
        }

        return ServerReadiness.From(monitoring.Configuration);
    }

    private ServerReadiness SafeReadiness(ServerOperationExecution execution)
    {
        try
        {
            return ResolveReadiness(execution);
        }
        catch (Exception)
        {
            return new ServerReadiness(null, null);
        }
    }

    private static ServerRuntimeReference Reference(
        ServerOperationExecution execution,
        string? runtimeId,
        ServerReadiness readiness) =>
        new(execution.ServerInstanceId, execution.HostingMode, runtimeId, readiness);

    private static ResolvedManifest? ParseResolvedManifest(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ResolvedManifest>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task EnterAsync(OperationRun run, ServerOperationStage stage, CancellationToken cancellationToken)
    {
        run.Stage = stage;
        await reporter.ReportStageAsync(run.Execution.OperationId, stage, cancellationToken);
    }

    private static void Require(string errorCode, string headline, IReadOnlyList<ServerIssue> issues)
    {
        if (issues.Count == 0)
        {
            return;
        }

        var message = issues.Count == 1
            ? issues[0].Message
            : $"{headline} {issues.Count} problems were found.";
        throw new LifecycleStepException(errorCode, message, issues);
    }

    // Stable codes and safe messages for classified deployment failures.
    internal static (string Code, string Message) Classify(DeploymentException exception) => exception.Kind switch
    {
        DeploymentFailureKind.Unsupported => ("hosting_mode_unavailable", exception.Message),
        DeploymentFailureKind.RuntimeUnavailable => ("container_runtime_unavailable", exception.Message),
        DeploymentFailureKind.InvalidConfiguration => ("configuration_invalid", exception.Message),
        DeploymentFailureKind.MissingArtifacts => ("artifacts_unavailable", exception.Message),
        DeploymentFailureKind.PolicyViolation => ("container_policy_violation", exception.Message),
        DeploymentFailureKind.CreateFailed => ("container_create_failed", exception.Message),
        DeploymentFailureKind.StartFailed => ("server_start_failed", exception.Message),
        DeploymentFailureKind.NotReady => ("server_not_ready", exception.Message),
        DeploymentFailureKind.StopFailed => ("server_stop_failed", exception.Message),
        DeploymentFailureKind.RemoveFailed => ("server_remove_failed", exception.Message),
        DeploymentFailureKind.Timeout => ("operation_timed_out", exception.Message),
        DeploymentFailureKind.CommandFailed => ("server_command_failed", exception.Message),
        DeploymentFailureKind.StorageMismatch => ("server_storage_mismatch", exception.Message),
        DeploymentFailureKind.Exited => ("server_exited", exception.Message),
        _ => ("lifecycle_failed", "The operation failed. Try again later.")
    };

    private async Task TryAsync(Func<Task> action, OperationRun run, string description)
    {
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Server operation {OperationId} step '{Step}' failed.",
                run.Execution.OperationId,
                description);
        }
    }

    // Adds the run's notes to the operation's result object.
    private static string? WithNotes(string? resultJson, IReadOnlyList<string> notes)
    {
        if (notes.Count == 0)
        {
            return resultJson;
        }

        var result = resultJson is null ? null : System.Text.Json.Nodes.JsonNode.Parse(resultJson) as System.Text.Json.Nodes.JsonObject;
        result ??= new System.Text.Json.Nodes.JsonObject();
        result["notes"] = new System.Text.Json.Nodes.JsonArray(notes.Select(note => (System.Text.Json.Nodes.JsonNode?)note).ToArray());
        return result.ToJsonString();
    }

    private sealed class OperationRun(ServerOperationExecution execution)
    {
        public ServerOperationExecution Execution { get; } = execution;
        public ServerOperationStage Stage { get; set; } = ServerOperationStage.Queued;

        // Safe remarks for the owner, reported with the result.
        public List<string> Notes { get; } = [];

        // True once runtime work may have changed anything outside the database.
        public bool ResourcesMayExist { get; set; }
    }

    // The owner cancelled the operation and the executor acknowledged it.
    private sealed class OwnerCancelledException(string message) : Exception(message);

    private sealed class LifecycleStepException(
        string errorCode,
        string message,
        IReadOnlyList<ServerIssue>? issues = null) : Exception(message)
    {
        public string ErrorCode { get; } = errorCode;
        public IReadOnlyList<ServerIssue> Issues { get; } = issues ?? [];
    }
}
