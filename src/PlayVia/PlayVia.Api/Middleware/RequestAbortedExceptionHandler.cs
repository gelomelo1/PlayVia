using Microsoft.AspNetCore.Diagnostics;

namespace PlayVia.Api.Middleware;

// A client that disconnects or supersedes a request cancels its token; that is
// not a server fault, so it must not surface as an unhandled 500.
internal sealed class RequestAbortedExceptionHandler : IExceptionHandler
{
    private const int ClientClosedRequest = 499;

    public ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not OperationCanceledException ||
            !httpContext.RequestAborted.IsCancellationRequested)
        {
            return ValueTask.FromResult(false);
        }

        httpContext.Response.StatusCode = ClientClosedRequest;
        return ValueTask.FromResult(true);
    }
}
