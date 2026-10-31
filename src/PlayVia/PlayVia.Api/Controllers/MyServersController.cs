using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Api.Controllers;

// The signed-in user's servers. Lifecycle requests return 202 Accepted with
// the operation they started; progress is read back through GET requests.
[ApiController]
[Authorize]
[Route("api/my-servers")]
[Produces("application/json")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class MyServersController(
    IMyServersService myServersService,
    IServerLifecycleService lifecycleService,
    IServerManagementService managementService) : OwnerControllerBase
{
    /// <summary>Returns all server cards, their progress and monitoring, and the aggregates.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(MyServersOverviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public Task<ActionResult<MyServersOverviewDto>> GetOverview(CancellationToken cancellationToken) =>
        RunAsync(userId => myServersService.GetOverviewAsync(userId, cancellationToken));

    /// <summary>Returns one server card with its current progress and monitoring.</summary>
    [HttpGet("{serverId:guid}")]
    [ProducesResponseType(typeof(ServerCardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerCardDto>> GetServer(Guid serverId, CancellationToken cancellationToken) =>
        RespondAsync<ServerCardDto>(async userId =>
            await myServersService.GetServerAsync(userId, serverId, cancellationToken) is { } server ? Ok(server) : NotFound());

    /// <summary>
    /// Returns one operation of the server with its stage, steps and outcome, also after it finished,
    /// so a client can follow the operation a request started until it completes.
    /// </summary>
    [HttpGet("{serverId:guid}/operations/{operationId:guid}")]
    [ProducesResponseType(typeof(ServerOperationProgressDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerOperationProgressDto>> GetOperation(
        Guid serverId,
        Guid operationId,
        CancellationToken cancellationToken) =>
        RespondAsync<ServerOperationProgressDto>(async userId =>
            await myServersService.GetOperationAsync(userId, serverId, operationId, cancellationToken) is { } operation
                ? Ok(operation)
                : NotFound());

    /// <summary>Validates the request and starts the server creation workflow.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> CreateServer(
        CreateServerRequest request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => lifecycleService.CreateAsync(userId, request, cancellationToken));

    /// <summary>Starts a stopped or failed server.</summary>
    [HttpPost("{serverId:guid}/start")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> StartServer(
        Guid serverId,
        ServerOperationRequest? request,
        CancellationToken cancellationToken) =>
        RequestAsync(serverId, ServerOperationType.Start, request, cancellationToken);

    /// <summary>
    /// Stops a running server without deleting it: gracefully (the default,
    /// optionally after a five-minute in-game countdown) or immediately.
    /// </summary>
    [HttpPost("{serverId:guid}/stop")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> StopServer(
        Guid serverId,
        ServerShutdownRequest? request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => managementService.RequestShutdownAsync(
            userId, serverId, ServerOperationType.Stop, request ?? new ServerShutdownRequest(), cancellationToken));

    /// <summary>Deletes the server and its runtime resources, including game data.</summary>
    [HttpDelete("{serverId:guid}")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> DeleteServer(
        Guid serverId,
        [FromQuery] string? idempotencyKey,
        CancellationToken cancellationToken) =>
        RequestAsync(serverId, ServerOperationType.Delete, new ServerOperationRequest(idempotencyKey), cancellationToken);

    private Task<ActionResult<ServerOperationAcceptedDto>> RequestAsync(
        Guid serverId,
        ServerOperationType type,
        ServerOperationRequest? request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => lifecycleService.RequestOperationAsync(
            userId, serverId, type, request?.IdempotencyKey, cancellationToken));
}
