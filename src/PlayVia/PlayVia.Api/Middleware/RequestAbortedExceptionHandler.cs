using Microsoft.AspNetCore.Diagnostics;

namespace PlayVia.Api.Middleware;

// A client that disconnects or supersedes a request cancels its token; that is
// not a server fault, so it must not surface as an unhandled 500. Controllers
// derived from OwnerControllerBase answer these themselves; this handler
// covers any other path.
internal sealed class RequestAbortedExceptionHandler : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (!ServerRequestProblems.IsAbortedRequest(exception, httpContext))
        {
            return ValueTask.FromResult(false);
        }

        httpContext.Response.StatusCode = ServerRequestProblems.ClientClosedRequest;
        return ValueTask.FromResult(true);
    }
}
