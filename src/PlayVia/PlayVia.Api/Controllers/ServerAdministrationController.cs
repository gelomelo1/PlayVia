using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PlayVia.Api.Extensions;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;

namespace PlayVia.Api.Controllers;

// Administrative adapter features of one of the signed-in user's servers:
// players, messages, whitelist, operators and the server log. Each action
// is validated by the adapter and sent as one console command; nothing
// reaches a shell. Reads explain unsupported features instead of failing.
[ApiController]
[Authorize]
[Route("api/my-servers/{serverId:guid}")]
[Produces("application/json")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ServerAdministrationController(IServerAdministrationService administration) : ControllerBase
{
    /// <summary>Kicks an online player with an optional message shown to that player.</summary>
    [HttpPost("players/kick")]
    [EnableRateLimiting("server-console")]
    [ProducesResponseType(typeof(GameActionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<ActionResult<GameActionResultDto>> KickPlayer(
        Guid serverId,
        KickPlayerRequest request,
        CancellationToken cancellationToken) =>
        RunAsync(userId => administration.KickAsync(userId, serverId, request, cancellationToken));

    /// <summary>Broadcasts a message to all players, or sends it privately to one player.</summary>
    [HttpPost("players/messages")]
    [EnableRateLimiting("server-console")]
    [ProducesResponseType(typeof(GameActionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<ActionResult<GameActionResultDto>> SendMessage(
        Guid serverId,
        SendMessageRequest request,
        CancellationToken cancellationToken) =>
        RunAsync(userId => administration.SendMessageAsync(userId, serverId, request, cancellationToken));

    /// <summary>Returns the whitelisted players when the whitelist feature is available.</summary>
    [HttpGet("whitelist")]
    [ProducesResponseType(typeof(ServerWhitelistDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerWhitelistDto>> GetWhitelist(Guid serverId, CancellationToken cancellationToken) =>
        RunAsync(userId => administration.GetWhitelistAsync(userId, serverId, cancellationToken));

    /// <summary>Adds or removes a whitelisted player, or turns whitelist enforcement on or off.</summary>
    [HttpPost("whitelist")]
    [EnableRateLimiting("server-console")]
    [ProducesResponseType(typeof(GameActionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<ActionResult<GameActionResultDto>> ChangeWhitelist(
        Guid serverId,
        WhitelistChangeRequest request,
        CancellationToken cancellationToken) =>
        RunAsync(userId => administration.ChangeWhitelistAsync(userId, serverId, request, cancellationToken));

    /// <summary>Returns the server operators when the operators feature is available.</summary>
    [HttpGet("operators")]
    [ProducesResponseType(typeof(ServerOperatorsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerOperatorsDto>> GetOperators(Guid serverId, CancellationToken cancellationToken) =>
        RunAsync(userId => administration.GetOperatorsAsync(userId, serverId, cancellationToken));

    /// <summary>Grants or revokes operator permissions.</summary>
    [HttpPost("operators")]
    [EnableRateLimiting("server-console")]
    [ProducesResponseType(typeof(GameActionResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<ActionResult<GameActionResultDto>> ChangeOperator(
        Guid serverId,
        OperatorChangeRequest request,
        CancellationToken cancellationToken) =>
        RunAsync(userId => administration.ChangeOperatorAsync(userId, serverId, request, cancellationToken));

    /// <summary>Returns the latest lines of the server log when the server log feature is available.</summary>
    [HttpGet("logs")]
    [ProducesResponseType(typeof(ServerLogDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerLogDto>> GetLog(
        Guid serverId,
        [FromQuery] int lines = 200,
        CancellationToken cancellationToken = default) =>
        RunAsync(userId => administration.GetLogAsync(userId, serverId, lines, cancellationToken));

    private async Task<ActionResult<T>> RunAsync<T>(Func<Guid, Task<T>> action)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        return Ok(await action(userId));
    }
}
