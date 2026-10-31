using System.Text;
using System.Text.Json;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// Settings stored in the server's configuration files (the active world's
// name is changed with the world it names, in ManageWorldsAsync). The MOTD is read by
// the game at startup only, so a running server is warned (if requested),
// stopped, changed and started again; the change counts as applied only when
// the file holds the new value and, for a running server, the restarted
// server reports it in the server list.
public sealed partial class ServerLifecyclePipeline
{
    private async Task<string?> UpdateMotdAsync(OperationRun run, CancellationToken cancellationToken)
    {
        var execution = run.Execution;
        var payload = ServerOperationPayload.Parse(execution.PayloadJson);
        var (strategy, reference, observation) = await ValidateExistingAsync(run, cancellationToken);
        var adapter = SettingsAdapter(execution);
        var setting = execution.VerifiedFeatures?.Contains(Adapters.FeatureKeys.Motd) == true
            ? adapter?.GetMotdSetting(execution.AdapterConfigurationJson!)
            : null;
        if (setting is null)
        {
            throw new LifecycleStepException("feature_unavailable", "This server's MOTD cannot be changed.");
        }
        if (payload.Motd is not { } requested || adapter!.ValidateMotd(requested) is not { IsValid: true } validation)
        {
            throw new LifecycleStepException("motd_invalid", "The requested MOTD is invalid.");
        }

        var motd = validation.Motd!;
        var wasRunning = observation.AnyRunning;
        await WarnBeforeChangeAsync(run, strategy, reference, wasRunning, cancellationToken);
        await StopForChangeAsync(run, strategy, reference, wasRunning, cancellationToken);

        // Only the motd entry changes; the rest of the file stays as it was.
        await EnterAsync(run, ServerOperationStage.ApplyingFileChanges, cancellationToken);
        var current = await ReadSettingsFileAsync(strategy, reference, setting.File, cancellationToken) ?? string.Empty;
        await WriteSettingsFileAsync(strategy, reference, setting.File, adapter.WriteMotd(current, motd), cancellationToken);
        var written = await ReadSettingsFileAsync(strategy, reference, setting.File, cancellationToken);
        if (written is null || adapter.ReadMotd(written) != motd)
        {
            throw new LifecycleStepException("motd_not_applied", "The MOTD could not be verified in the server's configuration file.");
        }

        if (!wasRunning)
        {
            run.Notes.Add("The server is stopped; players see the new MOTD after its next start.");
            return JsonSerializer.Serialize(new { motd, restarted = false }, JsonOptions);
        }

        await StartAndVerifyAsync(run, strategy, reference, cancellationToken);
        var live = await ReadLiveMotdAsync(strategy, reference, execution, cancellationToken);
        if (live is null)
        {
            run.Notes.Add("The new MOTD is in the configuration file, but the running server's MOTD could not be read to confirm it.");
        }
        else if (!SameText(live, adapter.DisplayText(motd)))
        {
            throw new LifecycleStepException(
                "motd_not_applied",
                "The server restarted, but it still reports a different MOTD. Its image may overwrite the configuration file.");
        }

        return JsonSerializer.Serialize(new { motd, restarted = true, verifiedLive = live is not null }, JsonOptions);
    }

    // Null when the file does not exist yet.
    private async Task<string?> ReadSettingsFileAsync(
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        ServerSettingsFile setting,
        CancellationToken cancellationToken)
    {
        var protectedList = ServerFileScript.ProtectedList([]);
        var stat = await strategy.RunFileCommandAsync(
            reference, setting.Service,
            ServerFileScript.Arguments("stat", setting.Directory, protectedList, string.Empty, setting.FileName),
            setting.FileUser, null, options.FileCommandTimeout, cancellationToken);
        if (stat.ExitCode == 4 && ServerFileScript.FailureCode(stat.ErrorOutput) == "not_found")
        {
            return null;
        }

        if (stat.ExitCode != 0 || stat.TimedOut || ServerFileScript.ParseStat(stat.Output).Type != ServerFileType.File)
        {
            throw new LifecycleStepException("settings_unreadable", "The server's configuration file could not be read.");
        }

        await using var stream = await strategy.OpenFileStreamAsync(
            reference, setting.Service,
            ServerFileScript.Arguments("read", setting.Directory, protectedList, string.Empty, setting.FileName),
            setting.FileUser, cancellationToken);
        using var reader = new StreamReader(stream, new UTF8Encoding(false), leaveOpen: true);
        try
        {
            return await reader.ReadToEndAsync(cancellationToken);
        }
        catch (IOException exception)
        {
            throw new LifecycleStepException("settings_unreadable", $"The server's configuration file could not be read. {exception.GetType().Name}");
        }
    }

    // Written to a temporary file next to it and renamed, as the game's user.
    private async Task WriteSettingsFileAsync(
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        ServerSettingsFile setting,
        string content,
        CancellationToken cancellationToken)
    {
        using var input = new MemoryStream(new UTF8Encoding(false).GetBytes(content), writable: false);
        var result = await strategy.RunFileCommandAsync(
            reference, setting.Service,
            ServerFileScript.Arguments("write", setting.Directory, ServerFileScript.ProtectedList([]), string.Empty, setting.FileName, "1"),
            setting.FileUser, input, options.FileCommandTimeout, cancellationToken);
        if (result.ExitCode != 0 || result.TimedOut)
        {
            throw new LifecycleStepException(
                "settings_unwritable",
                ServerFileScript.DescribeFailure(result.ExitCode, result.ErrorOutput));
        }
    }

    // What the restarted server reports through its game monitor (Server List Ping).
    private async Task<string?> ReadLiveMotdAsync(
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        ServerOperationExecution execution,
        CancellationToken cancellationToken)
    {
        var configuration = monitorRegistry.Parse(execution.MonitoringConfigurationJson).Configuration?.Game;
        if (configuration is null || monitorRegistry.Find(configuration.Type) is not { } monitor)
        {
            return null;
        }

        var observation = await strategy.InspectAsync(reference, includeResourceUsage: false, cancellationToken);
        var endpoint = observation.Services
            .Where(service => service.Service == configuration.Service)
            .SelectMany(service => service.Endpoints)
            .FirstOrDefault(item => item.ContainerPort == configuration.Port);
        if (endpoint is null)
        {
            return null;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.MonitoringTimeout);
        try
        {
            var snapshot = await monitor.GetSnapshotAsync(
                new GameMonitorEndpoint(endpoint.Host, endpoint.Port), configuration.Settings, timeout.Token);
            return snapshot.Availability == MonitoringAvailability.Available ? snapshot.Motd ?? string.Empty : null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private static bool SameText(string left, string right) =>
        string.Join(' ', left.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) ==
        string.Join(' ', right.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private IGameSettingsAdapter? SettingsAdapter(ServerOperationExecution execution) =>
        execution.AdapterConfigurationJson is { } json &&
        Adapters.AdapterConfigurationKey.Of(json) is { } key
            ? adapters.Find(key) as IGameSettingsAdapter
            : null;
}
