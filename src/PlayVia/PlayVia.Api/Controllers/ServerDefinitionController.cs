using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Interfaces;

namespace PlayVia.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/games/{gameId:guid}/server-definitions")]
[Produces("application/json")]
public sealed class ServerDefinitionController(
    IServerDefinitionService serverDefinitionService) : ControllerBase
{
    /// <summary>Returns details for a public, deployable server definition.</summary>
    [HttpGet("{serverDefinitionId:guid}")]
    [ProducesResponseType(typeof(ServerDefinitionDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ServerDefinitionDetailsDto>> GetDetails(
        Guid gameId,
        Guid serverDefinitionId,
        CancellationToken cancellationToken)
    {
        var definition = await serverDefinitionService.GetDetailsAsync(
            gameId,
            serverDefinitionId,
            cancellationToken);
        return definition is null ? NotFound() : Ok(definition);
    }

    /// <summary>Returns a definition and its selectable versions for server creation.</summary>
    [HttpGet("{serverDefinitionId:guid}/create")]
    [ProducesResponseType(typeof(CreateServerWithDefinitionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CreateServerWithDefinitionDto>> GetCreateServerData(
        Guid gameId,
        Guid serverDefinitionId,
        CancellationToken cancellationToken)
    {
        var data = await serverDefinitionService.GetCreateServerDataAsync(
            gameId,
            serverDefinitionId,
            cancellationToken);
        return data is null ? NotFound() : Ok(data);
    }

    /// <summary>Returns a selected version and its configuration for server creation.</summary>
    [HttpGet("{serverDefinitionId:guid}/create/{versionId:guid}")]
    [ProducesResponseType(typeof(CreateServerWithVersionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CreateServerWithVersionDto>> GetCreateServerDataByVersion(
        Guid gameId,
        Guid serverDefinitionId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var data = await serverDefinitionService.GetCreateServerDataByVersionAsync(
            gameId,
            serverDefinitionId,
            versionId,
            cancellationToken);
        return data is null ? NotFound() : Ok(data);
    }
}
