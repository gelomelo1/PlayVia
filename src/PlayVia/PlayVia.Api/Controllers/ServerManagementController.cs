using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
    IServerContentService content,
    IServerMotdService motd) : OwnerControllerBase
{
    /// <summary>Returns the server, its definition, adapter, feature availability and allowed actions.</summary>
    [HttpGet("details")]
    [ProducesResponseType(typeof(ServerDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerDetailsDto>> GetDetails(Guid serverId, CancellationToken cancellationToken) =>
        RespondAsync<ServerDetailsDto>(async userId =>
            await management.GetDetailsAsync(userId, serverId, cancellationToken) is { } details ? Ok(details) : NotFound());

    /// <summary>
    /// Returns every query-type adapter feature (live game statistics) in registry order with its
    /// value read from the running server; unsupported and unavailable features are explained.
    /// </summary>
    [HttpGet("statistics")]
    [ProducesResponseType(typeof(ServerLiveStatisticsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerLiveStatisticsDto>> GetStatistics(Guid serverId, CancellationToken cancellationToken) =>
        RunAsync(userId => management.GetStatisticsAsync(userId, serverId, cancellationToken));

    /// <summary>Returns the latest CPU and memory measurement of the server's containers.</summary>
    [HttpGet("resources")]
    [ProducesResponseType(typeof(ServerResourceUsageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerResourceUsageDto>> GetResourceUsage(Guid serverId, CancellationToken cancellationToken) =>
        RunAsync(userId => management.GetResourceUsageAsync(userId, serverId, cancellationToken));

    /// <summary>
    /// Returns recorded observations of a metric (player-count, cpu-percent or memory-bytes)
    /// for the last hours (default 24).
    /// </summary>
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
    public Task<ActionResult> CancelOperation(Guid serverId, Guid operationId, CancellationToken cancellationToken) =>
        RespondAsync(async userId =>
        {
            await management.CancelOperationAsync(userId, serverId, operationId, cancellationToken);
            return NoContent();
        });

    /// <summary>
    /// Starts maintenance mode on a stopped server: its container runs with the server's storage but without the
    /// game, so the terminal and the file manager can be used to repair it. Starting the server ends it.
    /// </summary>
    [HttpPost("maintenance/start")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> StartMaintenance(
        Guid serverId,
        ServerOperationRequest? request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => management.RequestMaintenanceAsync(
            userId, serverId, ServerOperationType.StartMaintenance, request?.IdempotencyKey, cancellationToken));

    /// <summary>Ends maintenance mode; the server stays stopped.</summary>
    [HttpPost("maintenance/stop")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> StopMaintenance(
        Guid serverId,
        ServerOperationRequest? request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => management.RequestMaintenanceAsync(
            userId, serverId, ServerOperationType.StopMaintenance, request?.IdempotencyKey, cancellationToken));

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
    public Task<ActionResult<ContentUploadAcceptedDto>> UploadMods(
        Guid serverId,
        IFormFile file,
        CancellationToken cancellationToken) =>
        AcceptAsync(async userId =>
        {
            await using var stream = file.OpenReadStream();
            return await content.UploadModsAsync(userId, serverId, stream, cancellationToken);
        });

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

    /// <summary>Deletes a staged (not active) mod permanently; the server keeps running.</summary>
    [HttpPost("mods/delete")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> DeleteStagedMod(
        Guid serverId,
        StagedContentDeletionRequest request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => content.DeleteStagedAsync(userId, serverId, ServerOperationType.ManageMods, request, cancellationToken));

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
    public Task<ActionResult<ContentUploadAcceptedDto>> UploadWorld(
        Guid serverId,
        IFormFile file,
        [FromForm] string name,
        CancellationToken cancellationToken) =>
        AcceptAsync(async userId =>
        {
            await using var stream = file.OpenReadStream();
            return await content.UploadWorldAsync(userId, serverId, name, stream, cancellationToken);
        });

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

    /// <summary>Deletes a staged (not active) world permanently; the server keeps running.</summary>
    [HttpPost("worlds/delete")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> DeleteStagedWorld(
        Guid serverId,
        StagedContentDeletionRequest request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => content.DeleteStagedAsync(userId, serverId, ServerOperationType.ManageWorlds, request, cancellationToken));

    /// <summary>
    /// Returns the message of the day as configured and as the running server reports it, and how a change takes effect.
    /// </summary>
    [HttpGet("motd")]
    [ProducesResponseType(typeof(ServerMotdDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ServerMotdDto>> GetMotd(Guid serverId, CancellationToken cancellationToken) =>
        RunAsync(userId => motd.GetAsync(userId, serverId, cancellationToken));

    /// <summary>
    /// Changes the message of the day; a running server is restarted with the chosen restart option.
    /// Returns the accepted operation, not a completed change.
    /// </summary>
    [HttpPut("motd")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerOperationAcceptedDto>> UpdateMotd(
        Guid serverId,
        UpdateMotdRequest request,
        CancellationToken cancellationToken) =>
        AcceptAsync(userId => motd.UpdateAsync(userId, serverId, request, cancellationToken));
}
