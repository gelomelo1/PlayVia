using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PlayVia.Application.Exceptions;

namespace PlayVia.Api.Middleware;

// Translates expected server, draft and operation rejections into problem
// details with a stable errorCode and safe issues.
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

        var statusCode = requestException.Kind switch
        {
            ServerRequestFailureKind.NotFound => StatusCodes.Status404NotFound,
            ServerRequestFailureKind.Conflict => StatusCodes.Status409Conflict,
            ServerRequestFailureKind.Unavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status400BadRequest
        };
        logger.LogInformation(
            "Server request rejected with {ErrorCode} ({StatusCode}).",
            requestException.ErrorCode,
            statusCode);

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = statusCode,
                Title = requestException.Kind switch
                {
                    ServerRequestFailureKind.NotFound => "Not found",
                    ServerRequestFailureKind.Conflict => "Conflicting request",
                    ServerRequestFailureKind.Unavailable => "Temporarily unavailable",
                    _ => "Invalid request"
                },
                Detail = requestException.Message,
                Instance = httpContext.Request.Path,
                Extensions =
                {
                    ["errorCode"] = requestException.ErrorCode,
                    ["issues"] = requestException.Issues
                }
            },
            cancellationToken);
        return true;
    }
}
