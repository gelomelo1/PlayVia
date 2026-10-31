using PlayVia.Application.Dtos.Servers;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Interfaces;

// Persistence boundary of the server lifecycle. Each method is one short
// database transaction; none spans runtime work, which a database rollback
// could not undo anyway.
public interface IServerLifecycleRepository
{
    // The version when the owner may use it for a new server, otherwise null.
    Task<LaunchableVersion?> GetLaunchableVersionAsync(
        Guid ownerUserId,
        Guid versionId,
        CancellationToken cancellationToken);

    Task<ServerOperationAcceptedDto?> FindCreateByIdempotencyKeyAsync(
        Guid ownerUserId,
        string idempotencyKey,
        CancellationToken cancellationToken);

    // Atomically ensures the deployment target, inserts the instance and its
    // Pending Create operation, and removes the referenced draft. Throws
    // ServerRequestException for conflicts and missing drafts or targets.
    Task<ServerOperationAcceptedDto> AddServerAsync(
        NewServerCommand command,
        CancellationToken cancellationToken);

    // Applies ServerLifecyclePolicy, records the new intent and inserts a
    // Pending operation. A repeated idempotency key returns the existing
    // operation. Throws ServerRequestException.
    Task<ServerOperationAcceptedDto> AcceptOperationAsync(
        ServerOperationCommand command,
        CancellationToken cancellationToken);

    // Atomic Pending -> Running transition.
    Task<ClaimResult> ClaimAsync(
        Guid operationId,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<ServerOperationExecution?> GetExecutionAsync(
        Guid operationId,
        CancellationToken cancellationToken);

    // Records an observed runtime state through ServerLifecyclePolicy, and the
    // runtime handle once one exists (or clears it after confirmed removal).
    Task RecordRuntimeAsync(
        Guid serverInstanceId,
        ServerRuntimeState state,
        DateTimeOffset observedAt,
        CancellationToken cancellationToken,
        ServerDeploymentHandle? handle = null,
        bool clearHandle = false);

    // Records whether the server runs in maintenance mode (since when), or not (null).
    Task RecordMaintenanceAsync(
        Guid serverInstanceId,
        DateTimeOffset? since,
        CancellationToken cancellationToken);

    // Confirmed removal: runtime state Deleted, DeletedAt set, handle cleared.
    Task MarkDeletedAsync(
        Guid serverInstanceId,
        DateTimeOffset deletedAt,
        CancellationToken cancellationToken);

    // True once the owner asked to cancel the operation.
    Task<bool> IsCancellationRequestedAsync(Guid operationId, CancellationToken cancellationToken);

    // Cancels a pending operation immediately, or flags a running one whose
    // executor can still stop safely (a shutdown countdown). Throws
    // ServerRequestException when the operation is missing or not cancellable.
    Task RequestCancellationAsync(
        Guid ownerUserId,
        Guid serverInstanceId,
        Guid operationId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetPendingOperationIdsAsync(
        DateTimeOffset createdBefore,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetRunningOperationIdsAsync(
        DateTimeOffset startedBefore,
        CancellationToken cancellationToken);
}

// Read side of the My Servers page: one query for all cards, including each
// card's latest operation.
public interface IMyServersRepository
{
    Task<IReadOnlyList<ServerCardEntry>> GetServersAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken);

    Task<ServerCardEntry?> GetServerAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken);

    // One operation of an owned, non-deleted server.
    Task<ServerOperationEntry?> GetOperationAsync(
        Guid ownerUserId,
        Guid serverId,
        Guid operationId,
        CancellationToken cancellationToken);
}

// Owner-scoped drafts. Another owner's draft behaves exactly like a missing one.
public interface IServerDraftRepository
{
    Task<IReadOnlyList<ServerDraftEntry>> ListAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken);

    Task<ServerDraftEntry?> GetAsync(
        Guid ownerUserId,
        Guid draftId,
        CancellationToken cancellationToken);

    Task<Guid> AddAsync(
        Guid ownerUserId,
        SaveDraftCommand command,
        CancellationToken cancellationToken);

    Task<bool> UpdateAsync(
        Guid ownerUserId,
        Guid draftId,
        SaveDraftCommand command,
        CancellationToken cancellationToken);

    Task<bool> DeleteAsync(
        Guid ownerUserId,
        Guid draftId,
        CancellationToken cancellationToken);

    // Whether the version exists and the owner may reference it in a draft.
    Task<bool> CanReferenceVersionAsync(
        Guid ownerUserId,
        Guid versionId,
        CancellationToken cancellationToken);
}
