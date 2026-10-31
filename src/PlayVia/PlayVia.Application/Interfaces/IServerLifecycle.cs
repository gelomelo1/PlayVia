using PlayVia.Application.Dtos.Servers;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Interfaces;

// Accepts lifecycle commands: validates them, persists intent and a Pending
// operation in one transaction, then dispatches execution. It never waits for
// the runtime. Throws ServerRequestException for rejected requests.
public interface IServerLifecycleService
{
    Task<ServerOperationAcceptedDto> CreateAsync(
        Guid ownerUserId,
        CreateServerRequest request,
        CancellationToken cancellationToken);

    Task<ServerOperationAcceptedDto> LaunchDraftAsync(
        Guid ownerUserId,
        Guid draftId,
        LaunchServerDraftRequest request,
        CancellationToken cancellationToken);

    Task<ServerOperationAcceptedDto> RequestOperationAsync(
        Guid ownerUserId,
        Guid serverId,
        ServerOperationType type,
        string? idempotencyKey,
        CancellationToken cancellationToken);

    // Accepts an operation whose payload the caller already validated against
    // the server's capabilities (shutdown modes, configuration, content).
    Task<ServerOperationAcceptedDto> AcceptAsync(
        ServerOperationCommand command,
        CancellationToken cancellationToken);
}

// Executes one persisted operation. Claiming is atomic, so repeated execution
// of the same operation never repeats its side effects: an operation that is
// already running is left to its executor (or to recovery once it is stale).
public interface IServerLifecyclePipeline
{
    Task ExecuteAsync(Guid operationId, CancellationToken cancellationToken);

    // Finishes an operation whose executor was interrupted: marks it failed and
    // records the runtime state actually observed. Never repeats its work.
    Task RecoverAsync(Guid operationId, CancellationToken cancellationToken);
}

// Hands a committed operation to the background executor.
public interface IServerOperationDispatcher
{
    void Dispatch(Guid operationId);
}

// Write side of operation progress. Every call commits independently of any
// transaction the pipeline uses.
public interface IServerOperationProgressReporter
{
    Task ReportStageAsync(
        Guid operationId,
        ServerOperationStage stage,
        CancellationToken cancellationToken);

    Task ReportSucceededAsync(
        Guid operationId,
        string? resultJson,
        CancellationToken cancellationToken);

    // When a warned shutdown will execute; null clears it.
    Task ReportScheduleAsync(
        Guid operationId,
        DateTimeOffset? scheduledFor,
        CancellationToken cancellationToken);

    Task ReportFailedAsync(
        Guid operationId,
        ServerOperationFailure failure,
        CancellationToken cancellationToken);
}

// Periodic recovery of operations that were never dispatched or whose
// executor stopped.
public interface IServerOperationRecoveryJob
{
    Task ExecuteAsync(CancellationToken cancellationToken);
}
