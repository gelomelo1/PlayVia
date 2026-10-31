using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlayVia.Api.Extensions;
using PlayVia.Api.Realtime;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;

namespace PlayVia.Api.Controllers;

// WebSocket endpoints of the real-time sessions. They are not REST
// operations and are excluded from the OpenAPI document; their message
// schemas (ServerSessionClientMessage, ServerSessionServerMessage) are
// published as components instead. The server is resolved from the signed-in
// owner; clients never name containers, users or commands to start.
[ApiController]
[Authorize]
[ApiExplorerSettings(IgnoreApi = true)]
[Route("api/my-servers/{serverId:guid}")]
public sealed class ServerSessionsController(
    ServerTerminalSessionHandler terminal,
    ServerConsoleSessionHandler console,
    ServerSessionOptions options,
    ILogger<ServerSessionsController> logger) : ControllerBase
{
    // The container command line; sessionId reconnects to a running shell.
    // columns and rows are the browser terminal's initial size.
    [HttpGet("terminal/session")]
    public Task Terminal(Guid serverId, [FromQuery] Guid? sessionId, [FromQuery] int? columns, [FromQuery] int? rows) =>
        AcceptAsync((socket, userId) => terminal.RunAsync(
            socket,
            userId,
            serverId,
            sessionId,
            new TerminalSize(columns ?? TerminalSize.Default.Columns, rows ?? TerminalSize.Default.Rows),
            HttpContext.RequestAborted));

    // The game server console.
    [HttpGet("console/session")]
    public Task GameConsole(Guid serverId) =>
        AcceptAsync((socket, userId) => console.RunAsync(socket, userId, serverId, HttpContext.RequestAborted));

    private async Task AcceptAsync(Func<ServerSessionSocket, Guid, Task> run)
    {
        if (!HttpContext.WebSockets.IsWebSocketRequest)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (!ServerSessionOrigins.IsAllowed(HttpContext, options))
        {
            logger.LogWarning("A session upgrade from origin {Origin} was rejected.", HttpContext.Request.Headers.Origin.ToString());
            HttpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (User.GetUserId() is not { } userId)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        using var webSocket = await HttpContext.WebSockets.AcceptWebSocketAsync();
        using var socket = new ServerSessionSocket(webSocket, options.SendTimeout, options.MaxInputCharacters * 4 + 1024);
        try
        {
            await run(socket, userId);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The response has been upgraded; nothing can be written anymore.
            logger.LogError(exception, "A server session failed.");
            webSocket.Abort();
        }
    }
}
