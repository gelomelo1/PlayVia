using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services.Adapters;

namespace PlayVia.Application.Services;

// Game console sessions. Commands go through the management service, which
// validates them with the adapter's command policy and re-checks ownership
// and the game-commands feature for every single command.
public sealed class ServerConsoleService(
    IServerManagementRepository repository,
    IServerManagementService management,
    ServerCapabilityEvaluator capabilities,
    IDeploymentStrategyResolver strategies,
    IGameAdapterRegistry adapters,
    IGameMonitorRegistry monitorRegistry,
    ServerSessionRateLimiter rateLimiter,
    ServerSessionOptions options,
    ILogger<ServerConsoleService> logger) : IServerConsoleService
{
    public async Task<ServerConsoleConnection> OpenAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var context = await repository.GetContextAsync(ownerUserId, serverId, cancellationToken)
            ?? throw ServerRequestException.NotFound("Server");
        capabilities.Require(context, FeatureKeys.GameCommands);

        var logs = capabilities.Evaluate(context, FeatureKeys.ServerLogs);
        var game = context.Adapter is { } adapter ? adapters.Find(adapter.Key) : null;
        var service = game is not null && context.AdapterConfigurationJson is { } json ? game.GetService(json) : null;
        if (logs.Availability != FeatureAvailability.Available || service is null)
        {
            return new ServerConsoleConnection(null, logs.Reason ?? "The server log is not available for this server.");
        }

        try
        {
            var card = context.Card;
            var stream = await strategies.Resolve(card.HostingMode).FollowLogsAsync(
                new ServerRuntimeReference(
                    card.Id,
                    card.HostingMode,
                    card.RuntimeId,
                    ServerReadiness.From(monitorRegistry.Parse(card.MonitoringConfigurationJson).Configuration)),
                service,
                options.ConsoleLogTailLines,
                cancellationToken);
            return new ServerConsoleConnection(stream, null, game!.RemoveFormatting);
        }
        catch (DeploymentException exception)
        {
            logger.LogInformation(exception, "The log of server {ServerId} cannot be followed.", serverId);
            return new ServerConsoleConnection(null, "The server log could not be opened; commands still work.");
        }
    }

    public Task<ConsoleCommandResultDto> ExecuteAsync(
        Guid ownerUserId,
        Guid serverId,
        string command,
        CancellationToken cancellationToken)
    {
        if (!rateLimiter.TryAcquire($"console:{ownerUserId}", options.MaxConsoleCommandsPerMinute, TimeSpan.FromMinutes(1)))
        {
            throw new ServerRequestException(
                ServerRequestFailureKind.Conflict,
                "rate_limited",
                $"At most {options.MaxConsoleCommandsPerMinute} commands per minute can be sent. Wait a moment.");
        }

        return management.ExecuteCommandAsync(ownerUserId, serverId, new ConsoleCommandRequest(command), cancellationToken);
    }
}
