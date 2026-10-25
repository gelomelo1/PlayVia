using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

// Explicit recovery policy: pending operations older than PendingRedispatchAge
// are dispatched again (claiming is atomic, so this is harmless), and running
// operations older than StaleRunningAge, which exceeds the executor's own
// timeout, are finished as interrupted after re-observing the runtime.
public sealed class ServerOperationRecoveryJob(
    IServerLifecycleRepository repository,
    IServerOperationDispatcher dispatcher,
    IServerLifecyclePipeline pipeline,
    ServerLifecycleOptions options,
    TimeProvider timeProvider,
    ILogger<ServerOperationRecoveryJob> logger) : IServerOperationRecoveryJob
{
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        foreach (var operationId in await repository.GetPendingOperationIdsAsync(
                     now - options.PendingRedispatchAge, cancellationToken))
        {
            try
            {
                dispatcher.Dispatch(operationId);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Pending server operation {OperationId} could not be dispatched.", operationId);
            }
        }

        foreach (var operationId in await repository.GetRunningOperationIdsAsync(
                     now - options.StaleRunningAge, cancellationToken))
        {
            logger.LogWarning("Server operation {OperationId} exceeded its execution time; recovering it.", operationId);
            await pipeline.RecoverAsync(operationId, cancellationToken);
        }
    }
}
