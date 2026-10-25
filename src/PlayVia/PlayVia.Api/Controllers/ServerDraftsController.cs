using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlayVia.Api.Extensions;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;

namespace PlayVia.Api.Controllers;

// The signed-in user's Create Server drafts. Saving or deleting a draft never
// creates or removes infrastructure; launching starts the normal creation workflow.
[ApiController]
[Authorize]
[Route("api/my-servers/drafts")]
[Produces("application/json")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ServerDraftsController(
    IServerDraftService draftService,
    IServerLifecycleService lifecycleService) : ControllerBase
{
    /// <summary>Returns the user's drafts, newest first.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ServerDraftDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<ServerDraftDto>>> GetDrafts(CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        return Ok(await draftService.ListAsync(userId, cancellationToken));
    }

    /// <summary>Returns one draft for resuming the Create Server wizard.</summary>
    [HttpGet("{draftId:guid}")]
    [ProducesResponseType(typeof(ServerDraftDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ServerDraftDto>> GetDraft(Guid draftId, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var draft = await draftService.GetAsync(userId, draftId, cancellationToken);
        return draft is null ? NotFound() : Ok(draft);
    }

    /// <summary>Saves the wizard's selections as a new draft.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ServerDraftDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ServerDraftDto>> CreateDraft(
        SaveServerDraftRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var draft = await draftService.CreateAsync(userId, request, cancellationToken);
        return CreatedAtAction(nameof(GetDraft), new { draftId = draft.Id }, draft);
    }

    /// <summary>Replaces a draft's selections.</summary>
    [HttpPut("{draftId:guid}")]
    [ProducesResponseType(typeof(ServerDraftDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ServerDraftDto>> UpdateDraft(
        Guid draftId,
        SaveServerDraftRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        return Ok(await draftService.UpdateAsync(userId, draftId, request, cancellationToken));
    }

    /// <summary>Deletes a draft. No server or infrastructure is affected.</summary>
    [HttpDelete("{draftId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteDraft(Guid draftId, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        await draftService.DeleteAsync(userId, draftId, cancellationToken);
        return NoContent();
    }

    /// <summary>Re-validates the draft and starts the server creation workflow.</summary>
    [HttpPost("{draftId:guid}/launch")]
    [ProducesResponseType(typeof(ServerOperationAcceptedDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ServerOperationAcceptedDto>> LaunchDraft(
        Guid draftId,
        LaunchServerDraftRequest? request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        return Accepted(await lifecycleService.LaunchDraftAsync(
            userId, draftId, request ?? new LaunchServerDraftRequest(), cancellationToken));
    }
}
