using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PlayVia.Api.Extensions;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Api.Controllers;

// Details, metrics and management of one of the signed-in user's servers.
// The server is always resolved from the authenticated owner; clients never
// supply container IDs, volume names or paths. Changes return 202 Accepted
// with the operation they started.
[ApiController]
[Authorize]
[Route("api/my-servers/{serverId:guid}")]
[Produces("application/json")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ServerManagementController(
    IServerManagementService management,
    IServerContentService content) : ControllerBase
{
    /// <summary>Returns the server, its definition, adapter, feature availability and allowed actions.</summary>
    [HttpGet("details")]
    [ProducesResponseType(typeof(ServerDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ServerDetailsDto>> GetDetails(Guid serverId, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var details = await management.GetDetailsAsync(userId, serverId, cancellationToken);
        return details is null ? NotFound() : Ok(details);
    }

    /// <summary>Returns live metrics read from the running server; unsupported metrics are explained.</summary>
    [HttpGet("metrics")]
    [ProducesResponseType(typeof(ServerMetricsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerMetricsDto>> GetMetrics(Guid serverId, CancellationToken cancellationToken) =>
        RunAsync(userId => management.GetMetricsAsync(userId, serverId, cancellationToken));

    /// <summary>Returns recorded observations of a metric for the last hours (default 24).</summary>
    [HttpGet("metrics/history")]
    [ProducesResponseType(typeof(ServerMetricHistoryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerMetricHistoryDto>> GetMetricHistory(
        Guid serverId,
        [FromQuery] string metric = "player-count",
        [FromQuery] int hours = 24,
        CancellationToken cancellationToken = default) =>
        RunAsync(userId => management.GetHistoryAsync(userId, serverId, metric, hours, cancellationToken));

    /// <summary>Runs a game console command through the server's adapter (never a shell).</summary>
    [HttpPost("console")]
    [EnableRateLimiting("server-console")]
    [ProducesResponseType(typeof(ConsoleCommandResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<ActionResult<ConsoleCommandResultDto>> ExecuteCommand(
        Guid serverId,
        ConsoleCommandRequest request,
        CancellationToken cancellationToken) =>
        RunAsync(userId => management.ExecuteCommandAsync(userId, serverId, request, cancellationToken));

    /// <summary>Returns the managed configuration fields with their current values.</summary>
    [HttpGet("configuration")]
    [ProducesResponseType(typeof(ServerConfigurationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerConfigurationDto>> GetConfiguration(Guid serverId, CancellationToken cancellationToken) =>
        RunAsync(userId => management.GetConfigurationAsync(userId, serverId, cancellationToken));

    /// <summary>Validates and saves a configuration revision and starts applying it.</summary>
    [HttpPut("configuration")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> UpdateConfiguration(
        Guid serverId,
        UpdateServerConfigurationRequest request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => management.UpdateConfigurationAsync(userId, serverId, request, cancellationToken));

    /// <summary>Restarts the server gracefully (optionally after a countdown) or immediately.</summary>
    [HttpPost("restart")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> RestartServer(
        Guid serverId,
        ServerShutdownRequest? request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => management.RequestShutdownAsync(
            userId, serverId, ServerOperationType.Restart, request ?? new ServerShutdownRequest(), cancellationToken));

    /// <summary>Cancels a pending operation or a running shutdown countdown.</summary>
    [HttpPost("operations/{operationId:guid}/cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelOperation(Guid serverId, Guid operationId, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        await management.CancelOperationAsync(userId, serverId, operationId, cancellationToken);
        return NoContent();
    }

    /// <summary>Returns backup records. Backups are a mock: nothing is stored or restorable.</summary>
    [HttpGet("backups")]
    [ProducesResponseType(typeof(ServerBackupsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerBackupsDto>> GetBackups(Guid serverId, CancellationToken cancellationToken) =>
        RunAsync(userId => management.GetBackupsAsync(userId, serverId, cancellationToken));

    /// <summary>Lists active and staged mods when the server supports mod management.</summary>
    [HttpGet("mods")]
    [ProducesResponseType(typeof(ServerModsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerModsDto>> GetMods(Guid serverId, CancellationToken cancellationToken) =>
        RunAsync(userId => content.GetModsAsync(userId, serverId, cancellationToken));

    /// <summary>Validates a ZIP of mod JARs and stages it in the server's storage.</summary>
    [HttpPost("mods/uploads")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ServerContentLimits.MaxModRequestBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = ServerContentLimits.MaxModRequestBytes)]
    [ProducesResponseType(typeof(ContentUploadAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ContentUploadAcceptedDto>> UploadMods(
        Guid serverId,
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        await using var stream = file.OpenReadStream();
        return Accepted(await content.UploadModsAsync(userId, serverId, stream, cancellationToken));
    }

    /// <summary>Moves a staged mod into the active mods folder, restarting a running server.</summary>
    [HttpPost("mods/activate")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> ActivateMod(
        Guid serverId,
        ModChangeRequest request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => content.ChangeModAsync(userId, serverId, activate: true, request, cancellationToken));

    /// <summary>Moves an active mod back to the staging folder, restarting a running server.</summary>
    [HttpPost("mods/deactivate")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> DeactivateMod(
        Guid serverId,
        ModChangeRequest request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => content.ChangeModAsync(userId, serverId, activate: false, request, cancellationToken));

    /// <summary>Lists the active and staged worlds when the server supports world management.</summary>
    [HttpGet("worlds")]
    [ProducesResponseType(typeof(ServerWorldsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerWorldsDto>> GetWorlds(Guid serverId, CancellationToken cancellationToken) =>
        RunAsync(userId => content.GetWorldsAsync(userId, serverId, cancellationToken));

    /// <summary>Validates a ZIP containing one world and stages it under the given name.</summary>
    [HttpPost("worlds/uploads")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ServerContentLimits.MaxWorldRequestBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = ServerContentLimits.MaxWorldRequestBytes)]
    [ProducesResponseType(typeof(ContentUploadAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ContentUploadAcceptedDto>> UploadWorld(
        Guid serverId,
        IFormFile file,
        [FromForm] string name,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        await using var stream = file.OpenReadStream();
        return Accepted(await content.UploadWorldAsync(userId, serverId, name, stream, cancellationToken));
    }

    /// <summary>Makes a staged world the active world; the previous world is kept, not deleted.</summary>
    [HttpPost("worlds/activate")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> ActivateWorld(
        Guid serverId,
        WorldActivationRequest request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => content.ActivateWorldAsync(userId, serverId, request, cancellationToken));

    private async Task<ActionResult<T>> RunAsync<T>(Func<Guid, Task<T>> action)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        return Ok(await action(userId));
    }

    private async Task<ActionResult<T>> AcceptAsync<T>(Func<Guid, Task<T>> action)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        return Accepted(await action(userId));
    }
}
