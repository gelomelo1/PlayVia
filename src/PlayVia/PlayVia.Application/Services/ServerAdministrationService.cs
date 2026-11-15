using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services.Adapters;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// Administrative adapter features of one owned server. The adapter turns each
// validated request into fixed console arguments; the target container is
// resolved from the instance, never from the client. Every change is
// re-authorized against the registry, the version's verification and the
// server state, and audited by command name.
public sealed class ServerAdministrationService(
    IServerManagementRepository repository,
    ServerCapabilityEvaluator capabilities,
    IDeploymentStrategyResolver strategies,
    IGameAdapterRegistry adapters,
    IGameMonitorRegistry monitorRegistry,
    ServerLifecycleOptions options,
    TimeProvider timeProvider,
    ILogger<ServerAdministrationService> logger) : IServerAdministrationService
{
    public async Task<GameActionResultDto> KickAsync(
        Guid ownerUserId,
        Guid serverId,
        KickPlayerRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (context, adapter) = await RequireAsync(ownerUserId, serverId, FeatureKeys.PlayerKick, cancellationToken);
        return await RunAsync(
            ownerUserId, context, adapter.PlanKick(context.AdapterConfigurationJson!, request.Player, request.Message),
            adapter, "player", cancellationToken);
    }

    public async Task<GameActionResultDto> SendMessageAsync(
        Guid ownerUserId,
        Guid serverId,
        SendMessageRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (context, adapter) = await RequireAsync(ownerUserId, serverId, FeatureKeys.PlayerMessages, cancellationToken);
        var player = string.IsNullOrWhiteSpace(request.Player) ? null : request.Player.Trim();
        return await RunAsync(
            ownerUserId, context, adapter.PlanMessage(context.AdapterConfigurationJson!, player, request.Message),
            adapter, "message", cancellationToken);
    }

    public async Task<ServerWhitelistDto> GetWhitelistAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        var feature = capabilities.Evaluate(context, FeatureKeys.Whitelist);
        if (feature.Availability != FeatureAvailability.Available || Adapter(context) is not { } adapter)
        {
            return new ServerWhitelistDto(feature, [], null, null);
        }

        var result = await ExecuteAsync(context, adapter.WhitelistListArguments(context.AdapterConfigurationJson!), cancellationToken);
        var players = result.Output is null ? null : adapter.ParseWhitelist(result.Output);
        return new ServerWhitelistDto(
            feature,
            players ?? [],
            result.Error ?? (players is null ? "The server's whitelist could not be interpreted." : null),
            timeProvider.GetUtcNow());
    }

    public async Task<GameActionResultDto> ChangeWhitelistAsync(
        Guid ownerUserId,
        Guid serverId,
        WhitelistChangeRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Enum.IsDefined(request.Action))
        {
            throw Invalid("whitelist_action_invalid", "The whitelist action is invalid.", "action");
        }

        var (context, adapter) = await RequireAsync(ownerUserId, serverId, FeatureKeys.Whitelist, cancellationToken);
        return await RunAsync(
            ownerUserId, context,
            adapter.PlanWhitelist(context.AdapterConfigurationJson!, request.Action, request.Player?.Trim()),
            adapter, "player", cancellationToken);
    }

    public async Task<ServerOperatorsDto> GetOperatorsAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        var feature = capabilities.Evaluate(context, FeatureKeys.Operators);
        if (feature.Availability != FeatureAvailability.Available || Adapter(context) is not { } adapter ||
            adapter.OperatorListArguments(context.AdapterConfigurationJson!) is not { } arguments)
        {
            return new ServerOperatorsDto(feature, [], null, null);
        }

        var result = await ExecuteAsync(context, arguments, cancellationToken);
        var operators = result.Output is null ? null : adapter.ParseOperators(result.Output);
        return new ServerOperatorsDto(
            feature,
            operators?.Select(item => new ServerOperatorDto(item.Name, item.Level)).ToArray() ?? [],
            result.Error ?? (operators is null ? "The server's operator list could not be read." : null),
            timeProvider.GetUtcNow());
    }

    public async Task<GameActionResultDto> ChangeOperatorAsync(
        Guid ownerUserId,
        Guid serverId,
        OperatorChangeRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Enum.IsDefined(request.Action))
        {
            throw Invalid("operator_action_invalid", "The operator action is invalid.", "action");
        }

        var (context, adapter) = await RequireAsync(ownerUserId, serverId, FeatureKeys.Operators, cancellationToken);
        return await RunAsync(
            ownerUserId, context,
            adapter.PlanOperator(context.AdapterConfigurationJson!, request.Action, request.Player?.Trim() ?? string.Empty),
            adapter, "player", cancellationToken);
    }

    public async Task<ServerLogDto> GetLogAsync(
        Guid ownerUserId,
        Guid serverId,
        int lines,
        CancellationToken cancellationToken)
    {
        if (lines < 1 || lines > options.MaxLogLines)
        {
            throw Invalid("lines_invalid", $"Between 1 and {options.MaxLogLines} lines can be requested.", "lines");
        }

        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        var feature = capabilities.Evaluate(context, FeatureKeys.ServerLogs);
        var service = Service(context);
        if (feature.Availability != FeatureAvailability.Available || service is null)
        {
            return new ServerLogDto(feature, [], false, null, null);
        }

        try
        {
            var text = await strategies.Resolve(context.Card.HostingMode).ReadLogsAsync(
                Reference(context), service, lines, options.ConsoleCommandTimeout, cancellationToken);
            var clean = ConsoleOutputSanitizer.Sanitize(text, options.MaxConsoleOutputCharacters * 8, Game(context));
            var all = clean.Split('\n');
            return new ServerLogDto(
                feature,
                all.TakeLast(lines).ToArray(),
                clean.Length >= options.MaxConsoleOutputCharacters * 8,
                null,
                timeProvider.GetUtcNow());
        }
        catch (DeploymentException exception)
        {
            logger.LogInformation(exception, "The log of server {ServerId} could not be read.", serverId);
            return new ServerLogDto(feature, [], false, "The server log could not be read. Try again in a moment.", null);
        }
    }

    private async Task<GameActionResultDto> RunAsync(
        Guid ownerUserId,
        ServerManagementContext context,
        ConsoleCommandPlan plan,
        IGameAdministrationAdapter adapter,
        string property,
        CancellationToken cancellationToken)
    {
        if (!plan.IsAllowed)
        {
            throw Invalid(plan.RejectionCode!, plan.RejectionMessage!, property);
        }

        var command = plan.Arguments![^1];
        logger.LogInformation(
            "User {UserId} ran the administrative command '{Command}' on server {ServerId}.",
            ownerUserId,
            command.Split(' ', 2)[0],
            context.Card.Id);

        var result = await ExecuteAsync(context, plan.Arguments!, cancellationToken);
        if (result.Output is null)
        {
            throw new ServerRequestException(ServerRequestFailureKind.Unavailable, "console_unavailable", result.Error!);
        }

        var outcome = adapter.InterpretOutcome(result.Output);
        return new GameActionResultDto(command, outcome.Succeeded, outcome.Message, timeProvider.GetUtcNow());
    }

    // Output, or a safe error when the command could not be run.
    private async Task<(string? Output, string? Error)> ExecuteAsync(
        ServerManagementContext context,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var service = Service(context);
        if (service is null)
        {
            return (null, "The game console is not available for this server.");
        }

        try
        {
            var result = await strategies.Resolve(context.Card.HostingMode).ExecuteAsync(
                Reference(context), service, arguments, options.ConsoleCommandTimeout, cancellationToken);
            if (result.TimedOut)
            {
                return (null, "The game server did not answer in time.");
            }

            return result.ExitCode == 0
                ? (ConsoleOutputSanitizer.Sanitize(result.Output, options.MaxConsoleOutputCharacters * 8, Game(context)), null)
                : (null, (Adapter(context) as IGameRuntimeAdapter)?.DescribeConsoleFailure(result)
                         ?? "The game server did not accept the command. It may still be starting.");
        }
        catch (DeploymentException exception)
        {
            logger.LogInformation(exception, "Console of server {ServerId} is unavailable.", context.Card.Id);
            return (null, "The game console is currently unavailable.");
        }
    }

    private async Task<(ServerManagementContext Context, IGameAdministrationAdapter Adapter)> RequireAsync(
        Guid ownerUserId,
        Guid serverId,
        string featureKey,
        CancellationToken cancellationToken)
    {
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        capabilities.Require(context, featureKey);
        return (context, Adapter(context) ?? throw new ServerRequestException(
            ServerRequestFailureKind.Conflict, "feature_unavailable", "This server's adapter has no administration support."));
    }

    private async Task<ServerManagementContext> RequireContextAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken) =>
        await repository.GetContextAsync(ownerUserId, serverId, cancellationToken)
        ?? throw ServerRequestException.NotFound("Server");

    private IGameAdapter? Game(ServerManagementContext context) =>
        context.Adapter is { } adapter ? adapters.Find(adapter.Key) : null;

    private IGameAdministrationAdapter? Adapter(ServerManagementContext context) =>
        context.Adapter is { } adapter && context.AdapterConfigurationJson is not null
            ? adapters.Find(adapter.Key) as IGameAdministrationAdapter
            : null;

    private string? Service(ServerManagementContext context) =>
        context.Adapter is { } adapter && context.AdapterConfigurationJson is { } json
            ? adapters.Find(adapter.Key)?.GetService(json)
            : null;

    private ServerRuntimeReference Reference(ServerManagementContext context) =>
        new(
            context.Card.Id,
            context.Card.HostingMode,
            context.Card.RuntimeId,
            ServerReadiness.From(monitorRegistry.Parse(context.Card.MonitoringConfigurationJson).Configuration));

    private static ServerRequestException Invalid(string code, string message, string property) =>
        new(ServerRequestFailureKind.Validation, code, message, [new ServerIssue(code, message, property)]);
}
