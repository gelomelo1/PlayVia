using Microsoft.AspNetCore.Mvc;
using PlayVia.Application.Exceptions;

namespace PlayVia.Api.Middleware;

// The response to an expected rejection, shared by OwnerControllerBase and
// ServerRequestExceptionHandler so that both answer identically: problem
// details with a stable errorCode and safe issues.
internal static class ServerRequestProblems
{
    // Nginx's "client closed request": the client gave up before the response.
    public const int ClientClosedRequest = 499;

    public static int StatusCode(ServerRequestException exception) => exception.Kind switch
    {
        ServerRequestFailureKind.NotFound => StatusCodes.Status404NotFound,
        ServerRequestFailureKind.Conflict => StatusCodes.Status409Conflict,
        ServerRequestFailureKind.Unavailable => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status400BadRequest
    };

    public static ProblemDetails Create(ServerRequestException exception, HttpContext httpContext, ILogger logger)
    {
        var statusCode = StatusCode(exception);
        logger.LogInformation(
            "Server request rejected with {ErrorCode} ({StatusCode}).",
            exception.ErrorCode,
            statusCode);
        return new ProblemDetails
        {
            Status = statusCode,
            Title = exception.Kind switch
            {
                ServerRequestFailureKind.NotFound => "Not found",
                ServerRequestFailureKind.Conflict => "Conflicting request",
                ServerRequestFailureKind.Unavailable => "Temporarily unavailable",
                _ => "Invalid request"
            },
            Detail = exception.Message,
            Instance = httpContext.Request.Path,
            Extensions =
            {
                ["errorCode"] = exception.ErrorCode,
                ["issues"] = exception.Issues
            }
        };
    }

    // True when the request's own token was cancelled because the client
    // disconnected or abandoned it; any other cancellation is a real failure.
    public static bool IsAbortedRequest(Exception exception, HttpContext httpContext) =>
        exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested;
}
