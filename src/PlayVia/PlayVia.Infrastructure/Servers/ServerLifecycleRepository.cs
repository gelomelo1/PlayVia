using Microsoft.EntityFrameworkCore;
using Npgsql;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Domain.Validations;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Servers;

// Persistence side of the server lifecycle. Every write is one SaveChanges
// call, i.e. one short transaction; the change tracker is cleared around each
// call because the pipeline keeps this repository for a long-running operation.
//
// Conflicting operations are prevented twice: ServerLifecyclePolicy rejects
// them, and the filtered unique index on active operations rejects the loser
// of a race. Row versions (xmin) protect instance and operation updates.
public sealed class ServerLifecycleRepository(
    PlayViaDbContext database) : IServerLifecycleRepository
{
    private const string ActiveOperationIndex = "IX_ServerOperations_ServerInstanceId_Active";
    private const string CreateIdempotencyIndex = "IX_ServerOperations_RequestedByUserId_CreateIdempotencyKey";
    private const string TestTargetIndex = "IX_DeploymentTargets_OwnerUserId_Test";

    public async Task<LaunchableVersion?> GetLaunchableVersionAsync(
        Guid ownerUserId,
        Guid versionId,
        CancellationToken cancellationToken) =>
        await database.ServerDefinitionVersions
            .AsNoTracking()
            .Where(ServerVersionQueries.Launchable(ownerUserId))
            .Where(version => version.Id == versionId)
            .Select(version => new LaunchableVersion(
                version.Id,
                version.ServerDefinitionId,
                version.ServerDefinition.GameId,
                version.UserManifestJson,
                version.ResolvedManifestJson!,
                version.MonitoringConfigurationJson))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<ServerOperationAcceptedDto?> FindCreateByIdempotencyKeyAsync(
        Guid ownerUserId,
        string idempotencyKey,
        CancellationToken cancellationToken) =>
        await database.ServerOperations
            .AsNoTracking()
            .Where(operation =>
                operation.Type == ServerOperationType.Create &&
                operation.IdempotencyKey == idempotencyKey &&
                operation.RequestedByUserId == ownerUserId &&
                operation.ServerInstance.OwnerUserId == ownerUserId)
            .Select(operation => new ServerOperationAcceptedDto(
                operation.ServerInstanceId,
                operation.Id,
                operation.Type,
                operation.Status,
                ServerLifecycleMessages.Accepted(ServerOperationType.Create)))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<ServerOperationAcceptedDto> AddServerAsync(
        NewServerCommand command,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            database.ChangeTracker.Clear();
            try
            {
                var targetId = await ResolveTargetAsync(command, cancellationToken);
                if (command.DraftId is { } draftId)
                {
                    var draft = await database.ServerDrafts.FirstOrDefaultAsync(
                            item => item.Id == draftId && item.OwnerUserId == command.OwnerUserId,
                            cancellationToken)
                        ?? throw ServerRequestException.NotFound("Draft");
                    database.ServerDrafts.Remove(draft);
                }

                var instance = new ServerInstance
                {
                    OwnerUserId = command.OwnerUserId,
                    CreatedByUserId = command.OwnerUserId,
                    ServerDefinitionVersionId = command.ServerDefinitionVersionId,
                    DeploymentTargetId = targetId,
                    Name = command.Name,
                    ConfigurationJson = command.ConfigurationJson,
                    ConfigurationRevision = 1,
                    // The create workflow provisions and starts the server.
                    DesiredState = ServerDesiredState.Running,
                    RuntimeState = ServerRuntimeState.Unknown
                };
                var operation = NewOperation(
                    instance.Id, command.OwnerUserId, ServerOperationType.Create, command.IdempotencyKey, command.PayloadJson);
                database.ServerInstances.Add(instance);
                database.ServerOperations.Add(operation);
                await database.SaveChangesAsync(cancellationToken);
                database.ChangeTracker.Clear();
                return Accepted(operation);
            }
            catch (DbUpdateException exception) when (ConstraintOf(exception) == CreateIdempotencyIndex &&
                                                      command.IdempotencyKey is not null)
            {
                // A concurrent submission with the same key won the race.
                database.ChangeTracker.Clear();
                return await FindCreateByIdempotencyKeyAsync(command.OwnerUserId, command.IdempotencyKey, cancellationToken)
                    ?? throw Conflict("operation_in_progress");
            }
            catch (DbUpdateException exception) when (ConstraintOf(exception) == TestTargetIndex && attempt < 2)
            {
                // Another request created the owner's Test target first; reuse it.
            }
            finally
            {
                database.ChangeTracker.Clear();
            }
        }
    }

    public async Task<ServerOperationAcceptedDto> AcceptOperationAsync(
        ServerOperationCommand command,
        CancellationToken cancellationToken)
    {
        database.ChangeTracker.Clear();
        try
        {
            var instance = await database.ServerInstances.FirstOrDefaultAsync(
                    item => item.Id == command.ServerInstanceId &&
                            item.OwnerUserId == command.OwnerUserId &&
                            item.DeletedAt == null,
                    cancellationToken)
                ?? throw ServerRequestException.NotFound("Server");

            if (command.IdempotencyKey is { } key)
            {
                var repeated = await database.ServerOperations
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        item => item.ServerInstanceId == instance.Id && item.IdempotencyKey == key,
                        cancellationToken);
                if (repeated is not null)
                {
                    return repeated.Type == command.Type
                        ? Accepted(repeated)
                        : throw Conflict("idempotency_key_conflict");
                }
            }

            var hasActive = await database.ServerOperations.AnyAsync(
                item => item.ServerInstanceId == instance.Id &&
                        (item.Status == ServerOperationStatus.Pending || item.Status == ServerOperationStatus.Running),
                cancellationToken);
            if (ServerLifecyclePolicy.GetRejection(instance, command.Type, hasActive) is { } rejection)
            {
                throw Conflict(rejection);
            }

            instance.DesiredState = command.Type switch
            {
                ServerOperationType.Start or ServerOperationType.Restart => ServerDesiredState.Running,
                ServerOperationType.Stop => ServerDesiredState.Stopped,
                ServerOperationType.Delete => ServerDesiredState.Deleted,
                _ => instance.DesiredState
            };
            instance.UpdatedByUserId = command.OwnerUserId;

            var payloadJson = command.PayloadJson;
            if (command.Configuration is { } change)
            {
                // The revision is incremented exactly once, together with the
                // operation that applies it; a stale editor gets a conflict.
                if (instance.ConfigurationRevision != change.ExpectedRevision)
                {
                    throw Conflict("configuration_changed");
                }

                instance.ConfigurationJson = change.ConfigurationJson;
                instance.ConfigurationRevision++;
                payloadJson = (ServerOperationPayload.Parse(payloadJson) with
                {
                    ConfigurationRevision = instance.ConfigurationRevision
                }).Serialize();
            }

            var operation = NewOperation(
                instance.Id, command.OwnerUserId, command.Type, command.IdempotencyKey, payloadJson);
            database.ServerOperations.Add(operation);
            await database.SaveChangesAsync(cancellationToken);
            return Accepted(operation);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw Conflict("server_changed", exception);
        }
        catch (DbUpdateException exception) when (ConstraintOf(exception) == ActiveOperationIndex)
        {
            throw Conflict("operation_in_progress", exception);
        }
        finally
        {
            database.ChangeTracker.Clear();
        }
    }

    public async Task<ClaimResult> ClaimAsync(
        Guid operationId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        database.ChangeTracker.Clear();
        try
        {
            var operation = await database.ServerOperations.FirstOrDefaultAsync(
                item => item.Id == operationId, cancellationToken);
            if (operation is null)
            {
                return new ClaimResult(ClaimOutcome.NotFound, null);
            }

            switch (operation.Status)
            {
                case ServerOperationStatus.Running:
                    return new ClaimResult(ClaimOutcome.AlreadyRunning, null);
                case not ServerOperationStatus.Pending:
                    return new ClaimResult(ClaimOutcome.Finished, null);
            }

            if (operation.CancellationRequestedAt is not null)
            {
                MarkCancelled(operation, now);
                await database.SaveChangesAsync(cancellationToken);
                return new ClaimResult(ClaimOutcome.Finished, null);
            }

            // The row version makes this a compare-and-swap: of two concurrent
            // claims exactly one commits.
            operation.Status = ServerOperationStatus.Running;
            operation.StartedAt = now;
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ClaimResult(ClaimOutcome.AlreadyRunning, null);
        }
        finally
        {
            database.ChangeTracker.Clear();
        }

        var execution = await GetExecutionAsync(operationId, cancellationToken);
        return execution is null
            ? new ClaimResult(ClaimOutcome.NotFound, null)
            : new ClaimResult(ClaimOutcome.Claimed, execution);
    }

    public async Task<ServerOperationExecution?> GetExecutionAsync(
        Guid operationId,
        CancellationToken cancellationToken)
    {
        var row = await database.ServerOperations
            .AsNoTracking()
            .Where(operation => operation.Id == operationId && operation.Status == ServerOperationStatus.Running)
            .Select(operation => new
            {
                operation.Id,
                operation.Type,
                operation.Stage,
                operation.CorrelationId,
                operation.ServerInstanceId,
                operation.ServerInstance.OwnerUserId,
                operation.ServerInstance.DeploymentTarget.HostingMode,
                operation.ServerInstance.RuntimeId,
                operation.ServerInstance.RuntimeState,
                operation.ServerInstance.DesiredState,
                operation.ServerInstance.ConfigurationJson,
                operation.ServerInstance.ServerDefinitionVersionId,
                operation.ServerInstance.ServerDefinitionVersion.UserManifestJson,
                operation.ServerInstance.ServerDefinitionVersion.ResolvedManifestJson,
                operation.ServerInstance.ServerDefinitionVersion.MonitoringConfigurationJson,
                operation.PayloadJson,
                operation.ServerInstance.ConfigurationRevision,
                operation.ServerInstance.MaintenanceSince,
                operation.ServerInstance.ServerDefinitionVersion.AdapterConfigurationJson,
                VerifiedFeatures = operation.ServerInstance.ServerDefinitionVersion.Features
                    .Where(feature => feature.Verification == FeatureVerification.Verified)
                    .Select(feature => feature.AdapterFeature.Key)
                    .ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        IReadOnlyList<ServerPackageFile> files = row.Type is ServerOperationType.Create or ServerOperationType.UpdateConfiguration
            ? await database.ServerDefinitionVersionFiles
                .AsNoTracking()
                .Where(file => file.ServerDefinitionVersionId == row.ServerDefinitionVersionId)
                .OrderBy(file => file.Path)
                .Select(file => new ServerPackageFile(
                    file.Path,
                    file.Artifact.Sha256,
                    file.Artifact.SizeBytes,
                    file.Artifact.StorageKey))
                .ToListAsync(cancellationToken)
            : [];

        return new ServerOperationExecution(
            row.Id,
            row.Type,
            row.Stage,
            row.CorrelationId,
            row.ServerInstanceId,
            row.OwnerUserId,
            row.HostingMode,
            row.RuntimeId,
            row.RuntimeState,
            row.DesiredState,
            row.ConfigurationJson,
            row.ServerDefinitionVersionId,
            row.UserManifestJson,
            row.ResolvedManifestJson,
            row.MonitoringConfigurationJson,
            files,
            row.PayloadJson,
            row.ConfigurationRevision,
            row.AdapterConfigurationJson,
            row.VerifiedFeatures,
            row.MaintenanceSince);
    }

    public async Task<bool> IsCancellationRequestedAsync(Guid operationId, CancellationToken cancellationToken) =>
        await database.ServerOperations
            .AsNoTracking()
            .AnyAsync(operation => operation.Id == operationId && operation.CancellationRequestedAt != null, cancellationToken);

    public async Task RequestCancellationAsync(
        Guid ownerUserId,
        Guid serverInstanceId,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        database.ChangeTracker.Clear();
        try
        {
            var operation = await database.ServerOperations.FirstOrDefaultAsync(
                    item => item.Id == operationId &&
                            item.ServerInstanceId == serverInstanceId &&
                            item.ServerInstance.OwnerUserId == ownerUserId &&
                            item.ServerInstance.DeletedAt == null,
                    cancellationToken)
                ?? throw ServerRequestException.NotFound("Operation");

            var now = DateTimeOffset.UtcNow;
            switch (operation.Status)
            {
                case ServerOperationStatus.Pending:
                    // Nothing has run yet; the row version stops a racing claim.
                    operation.CancellationRequestedAt = now;
                    MarkCancelled(operation, now);
                    break;
                case ServerOperationStatus.Running when operation.Stage == ServerOperationStage.WarningPlayers:
                    // The countdown acknowledges the request before anything irreversible happens.
                    operation.CancellationRequestedAt ??= now;
                    break;
                default:
                    throw new ServerRequestException(
                        ServerRequestFailureKind.Conflict,
                        "operation_not_cancellable",
                        "This operation can no longer be cancelled.");
            }

            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ServerRequestException(
                ServerRequestFailureKind.Conflict,
                "operation_not_cancellable",
                "The operation changed while it was being cancelled. Refresh and try again.",
                innerException: exception);
        }
        finally
        {
            database.ChangeTracker.Clear();
        }
    }

    private static void MarkCancelled(ServerOperation operation, DateTimeOffset now)
    {
        operation.Status = ServerOperationStatus.Cancelled;
        operation.StatusMessage = "The operation was cancelled before it started.";
        operation.ErrorCode = "operation_cancelled";
        operation.ErrorMessage = "The operation was cancelled before it started. Nothing was changed.";
        operation.CompletedAt = now;
    }

    public Task RecordRuntimeAsync(
        Guid serverInstanceId,
        ServerRuntimeState state,
        DateTimeOffset observedAt,
        CancellationToken cancellationToken,
        ServerDeploymentHandle? handle = null,
        bool clearHandle = false) =>
        UpdateInstanceAsync(
            serverInstanceId,
            instance =>
            {
                ServerLifecyclePolicy.TransitionRuntime(instance, state, observedAt);
                if (handle is not null)
                {
                    instance.RuntimeId = handle.RuntimeId;
                    instance.RuntimeMetadataJson = handle.RuntimeMetadataJson;
                }
                else if (clearHandle)
                {
                    instance.RuntimeId = null;
                    instance.RuntimeMetadataJson = "{}";
                }
            },
            cancellationToken);

    public Task RecordMaintenanceAsync(
        Guid serverInstanceId,
        DateTimeOffset? since,
        CancellationToken cancellationToken) =>
        UpdateInstanceAsync(serverInstanceId, instance => instance.MaintenanceSince = since, cancellationToken);

    public Task MarkDeletedAsync(
        Guid serverInstanceId,
        DateTimeOffset deletedAt,
        CancellationToken cancellationToken) =>
        UpdateInstanceAsync(
            serverInstanceId,
            instance =>
            {
                ServerLifecyclePolicy.TransitionRuntime(instance, ServerRuntimeState.Deleted, deletedAt);
                instance.DeletedAt = deletedAt;
                instance.RuntimeId = null;
                instance.RuntimeMetadataJson = "{}";
            },
            cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetPendingOperationIdsAsync(
        DateTimeOffset createdBefore,
        CancellationToken cancellationToken) =>
        await database.ServerOperations
            .AsNoTracking()
            .Where(operation => operation.Status == ServerOperationStatus.Pending && operation.CreatedAt < createdBefore)
            .OrderBy(operation => operation.CreatedAt)
            .Select(operation => operation.Id)
            .Take(100)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetRunningOperationIdsAsync(
        DateTimeOffset startedBefore,
        CancellationToken cancellationToken) =>
        await database.ServerOperations
            .AsNoTracking()
            .Where(operation => operation.Status == ServerOperationStatus.Running && operation.StartedAt < startedBefore)
            .OrderBy(operation => operation.StartedAt)
            .Select(operation => operation.Id)
            .Take(100)
            .ToListAsync(cancellationToken);

    private async Task<Guid> ResolveTargetAsync(NewServerCommand command, CancellationToken cancellationToken)
    {
        if (command.DeploymentTargetId is { } requested)
        {
            var owned = await database.DeploymentTargets.AnyAsync(
                target => target.Id == requested &&
                          target.OwnerUserId == command.OwnerUserId &&
                          target.HostingMode == command.HostingMode,
                cancellationToken);
            return owned
                ? requested
                : throw new ServerRequestException(
                    ServerRequestFailureKind.Validation,
                    "deployment_target_invalid",
                    "The selected deployment target is not available.",
                    [new ServerIssue("deployment_target_invalid", "The selected deployment target is not available.", "deploymentTargetId")]);
        }

        if (command.HostingMode != HostingMode.Test)
        {
            throw new ServerRequestException(
                ServerRequestFailureKind.Validation,
                "deployment_target_required",
                "Select a deployment target for this hosting mode.",
                [new ServerIssue("deployment_target_required", "Select a deployment target.", "deploymentTargetId")]);
        }

        // Every user has one implicit Test target: the backend machine itself.
        var existing = await database.DeploymentTargets
            .Where(target => target.OwnerUserId == command.OwnerUserId && target.HostingMode == HostingMode.Test)
            .Select(target => (Guid?)target.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is { } id)
        {
            return id;
        }

        var created = new DeploymentTarget
        {
            OwnerUserId = command.OwnerUserId,
            CreatedByUserId = command.OwnerUserId,
            Name = "Test (PlayVia backend)",
            HostingMode = HostingMode.Test,
            Status = DeploymentTargetStatus.Ready
        };
        database.DeploymentTargets.Add(created);
        return created.Id;
    }

    private async Task UpdateInstanceAsync(
        Guid serverInstanceId,
        Action<ServerInstance> apply,
        CancellationToken cancellationToken)
    {
        database.ChangeTracker.Clear();
        try
        {
            var instance = await database.ServerInstances.SingleAsync(
                item => item.Id == serverInstanceId, cancellationToken);
            apply(instance);
            await database.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            database.ChangeTracker.Clear();
        }
    }

    private static ServerOperation NewOperation(
        Guid serverInstanceId,
        Guid ownerUserId,
        ServerOperationType type,
        string? idempotencyKey,
        string payloadJson) =>
        new()
        {
            ServerInstanceId = serverInstanceId,
            RequestedByUserId = ownerUserId,
            CreatedByUserId = ownerUserId,
            Type = type,
            Status = ServerOperationStatus.Pending,
            Stage = ServerOperationStage.Queued,
            StageCode = ServerOperationStages.Code(ServerOperationStage.Queued),
            StatusMessage = ServerOperationStages.Message(type, ServerOperationStage.Queued),
            IdempotencyKey = idempotencyKey,
            PayloadJson = payloadJson
        };

    private static ServerOperationAcceptedDto Accepted(ServerOperation operation) =>
        new(
            operation.ServerInstanceId,
            operation.Id,
            operation.Type,
            operation.Status,
            ServerLifecycleMessages.Accepted(operation.Type));

    private static ServerRequestException Conflict(string code, Exception? innerException = null) =>
        new(
            code == "server_deleted" ? ServerRequestFailureKind.NotFound : ServerRequestFailureKind.Conflict,
            code,
            ServerLifecycleMessages.Rejection(code),
            innerException: innerException);

    private static string? ConstraintOf(DbUpdateException exception) =>
        (exception.InnerException as PostgresException)?.ConstraintName;
}
