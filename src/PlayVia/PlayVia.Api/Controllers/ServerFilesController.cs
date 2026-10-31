using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;

namespace PlayVia.Api.Controllers;

// The file manager of one of the signed-in user's servers. The server and its
// storage roots are resolved from the authenticated owner; clients send only
// a root ID and root-relative paths, which the service validates and the
// container confines to the root. Transfers are streamed in both directions.
[ApiController]
[Authorize]
[Route("api/my-servers/{serverId:guid}/files")]
[Produces("application/json")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ServerFilesController(IServerFileService files) : OwnerControllerBase
{
    /// <summary>Lists one directory of the server's persistent storage (the first root when none is given).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ServerFilesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public Task<ActionResult<ServerFilesDto>> List(
        Guid serverId,
        [FromQuery] string? root,
        [FromQuery] string? path,
        CancellationToken cancellationToken) =>
        RunAsync(userId => files.ListAsync(userId, serverId, root, path, cancellationToken));

    /// <summary>Returns a UTF-8 text file for viewing and editing; credential values are redacted.</summary>
    [HttpGet("text")]
    [ProducesResponseType(typeof(ServerTextFileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerTextFileDto>> ReadText(
        Guid serverId,
        [FromQuery] string root,
        [FromQuery] string path,
        CancellationToken cancellationToken) =>
        RunAsync(userId => files.ReadTextAsync(userId, serverId, root, path, cancellationToken));

    /// <summary>Saves a text file if it still has the version that was edited (or creates a new one).</summary>
    [HttpPut("text")]
    [ProducesResponseType(typeof(ServerFileChangeResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerFileChangeResultDto>> SaveText(
        Guid serverId,
        SaveServerTextFileRequest request,
        CancellationToken cancellationToken) =>
        RunAsync(userId => files.SaveTextAsync(userId, serverId, request, cancellationToken));

    /// <summary>Streams a file of the server's storage as a download.</summary>
    [HttpGet("download")]
    [Produces("application/octet-stream", "application/json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult> Download(
        Guid serverId,
        [FromQuery] string root,
        [FromQuery] string path,
        CancellationToken cancellationToken) =>
        RespondAsync(async userId =>
        {
            var download = await files.OpenDownloadAsync(userId, serverId, root, path, cancellationToken);
            // The stream is disposed with the response, which ends the read in the container.
            HttpContext.Response.RegisterForDisposeAsync(download);
            return File(download.Content, "application/octet-stream", download.FileName, enableRangeProcessing: false);
        });

    /// <summary>Uploads one file into a directory; an existing file is replaced only with overwrite.</summary>
    [HttpPost("upload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ServerFileOptions.MaxUploadRequestBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = ServerFileOptions.MaxUploadRequestBytes)]
    [ProducesResponseType(typeof(ServerFileChangeResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerFileChangeResultDto>> Upload(
        Guid serverId,
        IFormFile file,
        [FromForm] string root,
        [FromForm] string? directory,
        [FromForm] bool overwrite,
        CancellationToken cancellationToken) =>
        RunAsync(async userId =>
        {
            await using var stream = file.OpenReadStream();
            return await files.UploadAsync(
                userId, serverId, root, directory ?? string.Empty, file.FileName, stream, file.Length, overwrite, cancellationToken);
        });

    /// <summary>Creates a folder; it must not exist yet.</summary>
    [HttpPost("directories")]
    [ProducesResponseType(typeof(ServerFileChangeResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerFileChangeResultDto>> CreateDirectory(
        Guid serverId,
        ServerFilePathRequest request,
        CancellationToken cancellationToken) =>
        RunAsync(userId => files.CreateDirectoryAsync(userId, serverId, request, cancellationToken));

    /// <summary>Renames or moves a file or folder within its root; the destination must not exist.</summary>
    [HttpPost("move")]
    [ProducesResponseType(typeof(ServerFileChangeResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerFileChangeResultDto>> Move(
        Guid serverId,
        MoveServerFileRequest request,
        CancellationToken cancellationToken) =>
        RunAsync(userId => files.MoveAsync(userId, serverId, request, cancellationToken));

    /// <summary>Deletes a file or a folder with everything in it.</summary>
    [HttpPost("delete")]
    [ProducesResponseType(typeof(ServerFileChangeResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ServerFileChangeResultDto>> Delete(
        Guid serverId,
        ServerFilePathRequest request,
        CancellationToken cancellationToken) =>
        RunAsync(userId => files.DeleteAsync(userId, serverId, request, cancellationToken));
}
