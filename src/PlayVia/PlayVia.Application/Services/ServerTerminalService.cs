using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

// Opens container command line sessions. The container is resolved by the
// deployment strategy from the owned instance; the shell, its arguments and
// its (non-root by default) user come from configuration, never from the
// client. Every open and resume, and periodically every connection,
// re-checks ownership and runtime access.
public sealed class ServerTerminalService(
    IServerManagementRepository repository,
    ServerCapabilityEvaluator capabilities,
    IDeploymentStrategyResolver strategies,
    IGameMonitorRegistry monitorRegistry,
    ServerTerminalSessions sessions,
    ServerSessionOptions options,
    TimeProvider timeProvider,
    ILogger<ServerTerminalService> logger) : IServerTerminalService
{
    public const string CapabilityName = "The container command line";

    public async Task<ServerTerminalSession> OpenAsync(
        Guid ownerUserId,
        Guid serverId,
        TerminalSize size,
        CancellationToken cancellationToken)
    {
        if (!size.IsValid)
        {
            throw new ServerRequestException(
                ServerRequestFailureKind.Validation,
                "terminal_size_invalid",
                $"The terminal must have 2-{TerminalSize.MaxColumns} columns and 1-{TerminalSize.MaxRows} rows.");
        }

        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        capabilities.RequireRuntime(context, requiresRunning: true, CapabilityName, allowMaintenance: true);

        using var reservation = sessions.TryReserve(ownerUserId, serverId, out var rejection)
            ?? throw new ServerRequestException(ServerRequestFailureKind.Conflict, "session_limit_reached", rejection!);

        var card = context.Card;
        ServerShell shell;
        try
        {
            shell = await strategies.Resolve(card.HostingMode).OpenShellAsync(
                new ServerRuntimeReference(
                    card.Id,
                    card.HostingMode,
                    card.RuntimeId,
                    ServerReadiness.From(monitorRegistry.Parse(card.MonitoringConfigurationJson).Configuration)),
                options.TerminalShell,
                options.TerminalUser,
                size,
                cancellationToken);
        }
        catch (DeploymentException exception)
        {
            logger.LogInformation(exception, "No terminal could be opened for server {ServerId}.", serverId);
            throw new ServerRequestException(
                ServerRequestFailureKind.Unavailable,
                "terminal_unavailable",
                exception.Kind == DeploymentFailureKind.Unsupported
                    ? exception.Message
                    : "The server's container could not be reached. Make sure the server is running and try again.");
        }

        logger.LogInformation(
            "User {UserId} opened a container terminal in service {Service} of server {ServerId}.",
            ownerUserId,
            shell.Service,
            serverId);
        return sessions.Create(reservation, ownerUserId, serverId, shell.Service, shell.Process, timeProvider, logger);
    }

    public async Task<ServerTerminalSession?> ResumeAsync(
        Guid ownerUserId,
        Guid serverId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var session = sessions.Find(ownerUserId, serverId, sessionId);
        return session is not null && await AuthorizeAsync(ownerUserId, session, cancellationToken) ? session : null;
    }

    public async Task<bool> AuthorizeAsync(
        Guid ownerUserId,
        ServerTerminalSession session,
        CancellationToken cancellationToken)
    {
        // The server may have been deleted, stopped or transferred meanwhile.
        var context = session.OwnerUserId == ownerUserId
            ? await repository.GetContextAsync(ownerUserId, session.ServerId, cancellationToken)
            : null;
        if (context is null ||
            capabilities.EvaluateRuntime(context, requiresRunning: true, allowMaintenance: true).Availability != FeatureAvailability.Available)
        {
            logger.LogInformation(
                "Terminal session {SessionId} of server {ServerId} is no longer authorized.", session.Id, session.ServerId);
            await session.EndAsync("unauthorized", "The session ended because the server is no longer available to you.");
            return false;
        }

        return !session.HasEnded;
    }

    private async Task<ServerManagementContext> RequireContextAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken) =>
        await repository.GetContextAsync(ownerUserId, serverId, cancellationToken)
        ?? throw ServerRequestException.NotFound("Server");
}
