using System.Text;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Mappings;
using PlayVia.Application.Services.Adapters;
using PlayVia.Application.Validations;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// The MOTD feature of the Managed Config tab. The configured value is read
// from the configuration file the adapter names (no secret or path is
// returned), the live value from the game monitor. Changes are validated by
// the adapter and applied by an UpdateMotd operation, never directly.
public sealed class ServerMotdService(
    IServerManagementRepository repository,
    IServerLifecycleService lifecycle,
    ServerCapabilityEvaluator capabilities,
    IDeploymentStrategyResolver strategies,
    IGameAdapterRegistry adapters,
    IGameMonitorRegistry monitorRegistry,
    IServerMonitoringService monitoring,
    ServerLifecycleOptions options,
    ILogger<ServerMotdService> logger) : IServerMotdService
{
    private const string ApplyBehavior =
        "Minecraft reads the MOTD from server.properties when it starts and has no command that changes it while it runs. " +
        "PlayVia changes only the motd entry of that file; a running server is restarted with the restart option you choose.";

    public async Task<ServerMotdDto> GetAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken)
    {
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        var feature = capabilities.Evaluate(context, FeatureKeys.Motd);
        var (adapter, setting) = Setting(context);
        if (feature.Availability != FeatureAvailability.Available || adapter is null || setting is null)
        {
            return new ServerMotdDto(feature, null, null, setting?.AppliesAfterRestart ?? true, false,
                setting?.MaxLength ?? 0, null, ApplyBehavior);
        }

        string? configured = null;
        string? readError = null;
        try
        {
            configured = await ReadConfiguredAsync(context, adapter, setting, cancellationToken);
        }
        catch (Exception exception) when (exception is DeploymentException or IOException)
        {
            logger.LogInformation(exception, "The MOTD of server {ServerId} could not be read.", serverId);
            readError = "The server's configuration file could not be read. Try again in a moment.";
        }

        string? live = null;
        if (context.Card.RuntimeState == ServerRuntimeState.Running)
        {
            var snapshot = (await monitoring.GetSnapshotsAsync([MonitorRequest(context)], cancellationToken))[context.Card.Id].Game;
            live = snapshot.Availability == MonitoringAvailability.Available ? snapshot.Motd ?? string.Empty : null;
        }

        var pending = live is not null && configured is not null && !Same(live, adapter.DisplayText(configured));
        return new ServerMotdDto(feature, configured, live, setting.AppliesAfterRestart, pending, setting.MaxLength, readError, ApplyBehavior);
    }

    public async Task<ServerOperationAcceptedDto> UpdateAsync(
        Guid ownerUserId,
        Guid serverId,
        UpdateMotdRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        capabilities.Require(context, FeatureKeys.Motd);
        var (adapter, setting) = Setting(context);
        if (adapter is null || setting is null)
        {
            throw new ServerRequestException(ServerRequestFailureKind.Conflict, "feature_unavailable", "This server's MOTD cannot be changed.");
        }

        var validation = adapter.ValidateMotd(request.Motd);
        if (!validation.IsValid)
        {
            throw Invalid(validation.RejectionCode!, validation.RejectionMessage!, "motd");
        }

        var restart = request.Restart ?? new ServerRestartOptions();
        ServerRestartValidation.Require(context, restart, capabilities, adapters);
        logger.LogInformation("User {UserId} requested a MOTD change for server {ServerId}.", ownerUserId, serverId);
        return await lifecycle.AcceptAsync(
            new ServerOperationCommand(
                ownerUserId,
                serverId,
                ServerOperationType.UpdateMotd,
                request.IdempotencyKey,
                new ServerOperationPayload
                {
                    Motd = validation.Motd,
                    Mode = restart.Mode,
                    WarnPlayers = restart.WarnPlayers,
                    WarningMessage = restart.WarningMessage?.Trim() is { Length: > 0 } message ? message : null
                }.Serialize()),
            cancellationToken);
    }

    private async Task<string?> ReadConfiguredAsync(
        ServerManagementContext context,
        IGameSettingsAdapter adapter,
        MotdSetting setting,
        CancellationToken cancellationToken) =>
        // The image creates the file on the first start.
        await ServerFileScript.ReadSettingsFileAsync(
            strategies.Resolve(context.Card.HostingMode), Reference(context), setting.File,
            options.FileCommandTimeout, cancellationToken) is { } content
            ? adapter.ReadMotd(content)
            : null;

    private (IGameSettingsAdapter? Adapter, MotdSetting? Setting) Setting(ServerManagementContext context)
    {
        var adapter = context.Adapter is { } registered && context.AdapterConfigurationJson is not null
            ? adapters.Find(registered.Key) as IGameSettingsAdapter
            : null;
        return (adapter, adapter?.GetMotdSetting(context.AdapterConfigurationJson!));
    }

    private static bool Same(string left, string right) =>
        string.Join(' ', left.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) ==
        string.Join(' ', right.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private ServerRuntimeReference Reference(ServerManagementContext context) =>
        new(
            context.Card.Id,
            context.Card.HostingMode,
            context.Card.RuntimeId,
            ServerReadiness.From(monitorRegistry.Parse(context.Card.MonitoringConfigurationJson).Configuration));

    private ServerMonitorRequest MonitorRequest(ServerManagementContext context) =>
        new(
            context.Card.Id,
            context.Card.HostingMode,
            context.Card.RuntimeId,
            MyServersMappings.Status(context.Card) == ServerLifecycleStatus.Running,
            monitorRegistry.Parse(context.Card.MonitoringConfigurationJson).Configuration);

    private async Task<ServerManagementContext> RequireContextAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken) =>
        await repository.GetContextAsync(ownerUserId, serverId, cancellationToken)
        ?? throw ServerRequestException.NotFound("Server");

    private static ServerRequestException Invalid(string code, string message, string property) =>
        new(ServerRequestFailureKind.Validation, code, message, [new ServerIssue(code, message, property)]);
}
