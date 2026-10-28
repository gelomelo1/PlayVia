using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Validations;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// Accepts lifecycle commands. Validation happens before anything is persisted;
// intent and the Pending operation are saved in one transaction; execution is
// dispatched only after that commit. A failed dispatch is not an error for the
// caller: the recovery job dispatches operations that are still pending.
public sealed class ServerLifecycleService(
    IServerLifecycleRepository repository,
    IServerDraftRepository drafts,
    IDeploymentStrategyResolver strategies,
    ServerConfigurationResolver configurationResolver,
    IServerOperationDispatcher dispatcher,
    ILogger<ServerLifecycleService> logger) : IServerLifecycleService
{
    public async Task<ServerOperationAcceptedDto> CreateAsync(
        Guid ownerUserId,
        CreateServerRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Reject("request_invalid", "The server request is invalid.", ServerRequestValidator.ValidateCreate(request));

        // A repeated submission returns the operation it already started.
        if (request.IdempotencyKey is { } key &&
            await repository.FindCreateByIdempotencyKeyAsync(ownerUserId, key, cancellationToken) is { } existing)
        {
            return existing;
        }

        if (strategies.GetUnavailableReason(request.HostingMode) is { } unavailable)
        {
            throw new ServerRequestException(
                ServerRequestFailureKind.Validation,
                "hosting_mode_unavailable",
                unavailable,
                [new ServerIssue("hosting_mode_unavailable", unavailable, "hostingMode")]);
        }

        var version = await repository.GetLaunchableVersionAsync(
                ownerUserId, request.ServerDefinitionVersionId, cancellationToken)
            ?? throw new ServerRequestException(
                ServerRequestFailureKind.Validation,
                "version_unavailable",
                "The selected server definition version is not available for new servers. Choose another version.",
                [new ServerIssue("version_unavailable", "The selected version is not available for new servers.", "serverDefinitionVersionId")]);

        var configuration = request.Configuration ?? new Dictionary<string, System.Text.Json.JsonElement>();
        var resolution = configurationResolver.Resolve(version.UserManifestJson, configuration);
        Reject("configuration_invalid", "The server configuration is invalid.", resolution.Issues);

        var accepted = await repository.AddServerAsync(
            new NewServerCommand(
                ownerUserId,
                version.VersionId,
                ServerRequestValidator.NormalizeName(request.Name),
                ServerRequestValidator.SerializeConfiguration(configuration),
                request.HostingMode,
                request.DeploymentTargetId,
                request.DraftId,
                request.IdempotencyKey,
                """{"configurationRevision":1}"""),
            cancellationToken);
        Dispatch(accepted.OperationId);
        return accepted;
    }

    public async Task<ServerOperationAcceptedDto> LaunchDraftAsync(
        Guid ownerUserId,
        Guid draftId,
        LaunchServerDraftRequest request,
        CancellationToken cancellationToken)
    {
        var draft = await drafts.GetAsync(ownerUserId, draftId, cancellationToken)
            ?? throw ServerRequestException.NotFound("Draft");

        // A saved draft is re-validated like any new request.
        return await CreateAsync(
            ownerUserId,
            new CreateServerRequest(
                draft.ServerDefinitionVersionId,
                draft.Name,
                ServerRequestValidator.DeserializeConfiguration(draft.ConfigurationJson),
                draft.HostingMode,
                draft.DeploymentTargetId,
                draft.Id,
                request.IdempotencyKey),
            cancellationToken);
    }

    public async Task<ServerOperationAcceptedDto> RequestOperationAsync(
        Guid ownerUserId,
        Guid serverId,
        ServerOperationType type,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (type is not (ServerOperationType.Start or ServerOperationType.Stop or ServerOperationType.Delete or
            ServerOperationType.Restart))
        {
            throw new ServerRequestException(
                ServerRequestFailureKind.Validation,
                "operation_not_supported",
                "This operation is not supported.");
        }

        return await AcceptAsync(new ServerOperationCommand(ownerUserId, serverId, type, idempotencyKey), cancellationToken);
    }

    public async Task<ServerOperationAcceptedDto> AcceptAsync(
        ServerOperationCommand command,
        CancellationToken cancellationToken)
    {
        var issues = new List<ServerIssue>();
        ServerRequestValidator.ValidateIdempotencyKey(command.IdempotencyKey, issues);
        Reject("request_invalid", "The request is invalid.", issues);

        var accepted = await repository.AcceptOperationAsync(command, cancellationToken);
        Dispatch(accepted.OperationId);
        return accepted;
    }

    private void Dispatch(Guid operationId)
    {
        try
        {
            dispatcher.Dispatch(operationId);
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Server operation {OperationId} was saved but could not be dispatched; recovery will dispatch it.",
                operationId);
        }
    }

    private static void Reject(string errorCode, string headline, IReadOnlyList<ServerIssue> issues)
    {
        if (issues.Count == 0)
        {
            return;
        }

        throw new ServerRequestException(
            ServerRequestFailureKind.Validation,
            errorCode,
            issues.Count == 1 ? issues[0].Message : $"{headline} {issues.Count} problems were found.",
            issues);
    }
}
