using Microsoft.AspNetCore.Mvc;
using PlayVia.Api.Extensions;
using PlayVia.Api.Middleware;
using PlayVia.Application.Exceptions;

namespace PlayVia.Api.Controllers;

// Endpoints of the signed-in user's own servers and drafts. Two outcomes of
// these requests are expected rather than faults: a rejection
// (ServerRequestException: not found, conflict, invalid, unavailable) and a
// request the client abandoned (its RequestAborted token was cancelled, for
// example when a page or tab closed mid-request). Both are answered here, at
// the controller boundary, so they never leave application code as
// exceptions for the framework to catch. Everything else still propagates to
// the exception handlers and is logged as an error.
public abstract class OwnerControllerBase : ControllerBase
{
    protected Task<ActionResult<T>> RunAsync<T>(Func<Guid, Task<T>> action) =>
        RespondAsync<T>(async userId => Ok(await action(userId)));

    protected Task<ActionResult<T>> AcceptAsync<T>(Func<Guid, Task<T>> action) =>
        RespondAsync<T>(async userId => Accepted(await action(userId)));

    protected async Task<ActionResult<T>> RespondAsync<T>(Func<Guid, Task<ActionResult>> action) =>
        await RespondAsync(action);

    protected async Task<ActionResult> RespondAsync(Func<Guid, Task<ActionResult>> action)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        try
        {
            return await action(userId);
        }
        catch (ServerRequestException exception)
        {
            var problem = ServerRequestProblems.Create(exception, HttpContext, Logger);
            return new ObjectResult(problem) { StatusCode = problem.Status };
        }
        catch (OperationCanceledException exception) when (ServerRequestProblems.IsAbortedRequest(exception, HttpContext))
        {
            Logger.LogDebug("The client abandoned {Method} {Path}.", Request.Method, Request.Path);
            return StatusCode(ServerRequestProblems.ClientClosedRequest);
        }
    }

    private ILogger Logger =>
        HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(GetType());
}
