using Microsoft.AspNetCore.Diagnostics;
using PlayVia.Application.Exceptions;

namespace PlayVia.Api.Middleware;

// Translates expected server, draft and operation rejections into problem
// details with a stable errorCode and safe issues. Controllers derived from
// OwnerControllerBase answer these themselves; this handler covers any other
// path that lets one escape.
internal sealed class ServerRequestExceptionHandler(
    ILogger<ServerRequestExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not ServerRequestException requestException)
        {
            return false;
        }

        var problem = ServerRequestProblems.Create(requestException, httpContext, logger);
        httpContext.Response.StatusCode = problem.Status!.Value;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }
}
