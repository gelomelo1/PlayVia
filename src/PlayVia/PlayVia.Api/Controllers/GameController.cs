using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Interfaces;

namespace PlayVia.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/games")]
[Produces("application/json")]
public sealed class GameController(IGameService gameService) : ControllerBase
{
    /// <summary>Returns all active games in the public catalog.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<GameSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<IReadOnlyList<GameSummaryDto>>> GetAll(
        CancellationToken cancellationToken)
    {
        var games = await gameService.GetAllAsync(cancellationToken);
        return Ok(games);
    }

    /// <summary>Returns details for one active game in the public catalog.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(GameDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<GameDetailsDto>> GetDetailsById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var game = await gameService.GetDetailsByIdAsync(id, cancellationToken);
        return game is null ? NotFound() : Ok(game);
    }

    /// <summary>Returns all selectable definitions and versions for server creation.</summary>
    [HttpGet("{id:guid}/create")]
    [ProducesResponseType(typeof(CreateServerWithGameDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CreateServerWithGameDto>> GetCreateServerData(
        Guid id,
        CancellationToken cancellationToken)
    {
        var data = await gameService.GetCreateServerDataAsync(id, cancellationToken);
        return data is null ? NotFound() : Ok(data);
    }
}
