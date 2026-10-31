using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PlayVia.Api.Controllers;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;

namespace PlayVia.Tests;

// The controller boundary of the owner's endpoints: expected outcomes are
// answered without the exception leaving application code; everything else
// still propagates to the exception handlers.
public sealed class OwnerControllerBaseTests
{
    private sealed class Probe : OwnerControllerBase
    {
        public Task<ActionResult<int>> Run(Func<Guid, Task<int>> action) => RunAsync(action);

        public Task<ActionResult<int>> Accept(Func<Guid, Task<int>> action) => AcceptAsync(action);
    }

    private static readonly Guid User = Guid.NewGuid();

    private static (Probe Controller, CancellationTokenSource Aborted) Create(bool signedIn = true)
    {
        var aborted = new CancellationTokenSource();
        var context = new DefaultHttpContext
        {
            RequestAborted = aborted.Token,
            RequestServices = new ServiceCollection()
                .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
                .BuildServiceProvider(),
            User = signedIn
                ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, User.ToString())], "test"))
                : new ClaimsPrincipal(new ClaimsIdentity())
        };
        context.Request.Method = "POST";
        context.Request.Path = "/api/my-servers/1/worlds/uploads";
        return (new Probe { ControllerContext = new ControllerContext { HttpContext = context } }, aborted);
    }

    [Fact]
    public async Task ResultsAreReturnedForTheSignedInUser()
    {
        var (controller, _) = Create();
        Guid? seen = null;

        var ok = (await controller.Run(userId => Task.FromResult((seen = userId) is null ? 0 : 7))).Result;
        var accepted = (await controller.Accept(_ => Task.FromResult(8))).Result;

        Assert.Equal(User, seen);
        Assert.Equal(7, Assert.IsType<OkObjectResult>(ok).Value);
        Assert.Equal(8, Assert.IsType<AcceptedResult>(accepted).Value);
        Assert.IsType<UnauthorizedResult>((await Create(signedIn: false).Controller.Run(_ => Task.FromResult(1))).Result);
    }

    [Fact]
    public async Task RejectionsBecomeProblemDetailsWithTheirErrorCode()
    {
        var (controller, _) = Create();

        var result = Assert.IsType<ObjectResult>((await controller.Run(_ => throw new ServerRequestException(
            ServerRequestFailureKind.Conflict,
            "operation_in_progress",
            "Another operation is already in progress for this server.",
            [new ServerIssue("operation_in_progress", "Wait for it to finish.", "name")]))).Result);

        Assert.Equal(StatusCodes.Status409Conflict, result.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.Equal("Conflicting request", problem.Title);
        Assert.Equal("Another operation is already in progress for this server.", problem.Detail);
        Assert.Equal("/api/my-servers/1/worlds/uploads", problem.Instance);
        Assert.Equal("operation_in_progress", problem.Extensions["errorCode"]);
        Assert.Equal("name", Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<ServerIssue>>(problem.Extensions["issues"])).Property);
        Assert.Equal(StatusCodes.Status404NotFound,
            Assert.IsType<ObjectResult>((await controller.Run(_ => throw ServerRequestException.NotFound("Server"))).Result).StatusCode);
    }

    [Fact]
    public async Task ARequestTheClientAbandonedEndsWith499()
    {
        var (controller, aborted) = Create();

        var result = await controller.Run(async _ =>
        {
            await aborted.CancelAsync();
            aborted.Token.ThrowIfCancellationRequested();
            return 1;
        });

        Assert.Equal(499, Assert.IsType<StatusCodeResult>(result.Result).StatusCode);
    }

    [Fact]
    public async Task OtherFailuresStillPropagateToTheErrorHandler()
    {
        var (controller, _) = Create();

        // A timeout inside the server is a failure, not an abandoned request.
        await Assert.ThrowsAsync<TaskCanceledException>(() =>
            controller.Run(_ => Task.FromException<int>(new TaskCanceledException("Timed out."))));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            controller.Run(_ => throw new InvalidOperationException("Unexpected.")));
    }
}
