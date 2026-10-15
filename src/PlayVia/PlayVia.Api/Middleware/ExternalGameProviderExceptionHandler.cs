using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PlayVia.Application.Exceptions;

namespace PlayVia.Api.Middleware;

internal sealed class ExternalGameProviderExceptionHandler(
    ILogger<ExternalGameProviderExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not ExternalGameProviderException providerException)
        {
            return false;
        }

        logger.LogError(
            exception,
            "External game provider {ProviderName} failed.",
            providerException.ProviderName);

        var isRateLimited =
            providerException.UpstreamStatusCode == System.Net.HttpStatusCode.TooManyRequests;
        var statusCode = isRateLimited
            ? StatusCodes.Status503ServiceUnavailable
            : StatusCodes.Status502BadGateway;
        httpContext.Response.StatusCode = statusCode;
        if (isRateLimited && providerException.RetryAfterSeconds is { } retryAfter)
        {
            httpContext.Response.Headers.RetryAfter = retryAfter.ToString();
        }

        await httpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = statusCode,
                Title = isRateLimited
                    ? "Game metadata provider is rate limited"
                    : "Game metadata provider unavailable",
                Detail = "Game metadata could not be retrieved.",
                Instance = httpContext.Request.Path
            },
            cancellationToken);
        return true;
    }
}
