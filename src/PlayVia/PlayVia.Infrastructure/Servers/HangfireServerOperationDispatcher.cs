using Hangfire;
using PlayVia.Application.Interfaces;

namespace PlayVia.Infrastructure.Servers;

// Queues committed operations for ServerOperationJob. Dispatching the same
// operation twice is harmless: only one execution can claim it.
public sealed class HangfireServerOperationDispatcher(
    IBackgroundJobClient backgroundJobClient) : IServerOperationDispatcher
{
    public void Dispatch(Guid operationId) =>
        backgroundJobClient.Enqueue<ServerOperationJob>(
            job => job.ExecuteAsync(operationId, CancellationToken.None));
}

public sealed class ServerOperationJob(IServerLifecyclePipeline pipeline)
{
    // Never retried automatically: runtime actions are not blindly repeatable.
    // Hangfire passes its shutdown token in place of CancellationToken.None.
    [Queue("servers")]
    [AutomaticRetry(Attempts = 0)]
    public Task ExecuteAsync(Guid operationId, CancellationToken cancellationToken) =>
        pipeline.ExecuteAsync(operationId, cancellationToken);
}
