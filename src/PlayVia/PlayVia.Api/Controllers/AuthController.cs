using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PlayVia.Application.Dtos.Authentication;
using PlayVia.Application.Interfaces;

namespace PlayVia.Api.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AuthController(
    IAuthService authService,
    IAntiforgery antiforgery) : ControllerBase
{
    /// <summary>Issues the antiforgery token required by state-changing auth requests.</summary>
    [HttpGet("csrf")]
    [ProducesResponseType(typeof(CsrfTokenResponse), StatusCodes.Status200OK)]
    public ActionResult<CsrfTokenResponse> GetCsrfToken()
    {
        Response.Headers.CacheControl = "no-store";
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        if (string.IsNullOrEmpty(tokens.RequestToken))
        {
            throw new InvalidOperationException("An antiforgery request token could not be issued.");
        }

        return Ok(new CsrfTokenResponse(tokens.RequestToken));
    }

    /// <summary>Creates an account and queues an email confirmation message.</summary>
    [HttpPost("register")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType(typeof(AuthMessageResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register(
        RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authService.RegisterAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            return BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]>
                {
                    ["password"] = result.Errors.ToArray()
                }));
        }

        return Accepted(new AuthMessageResponse(
            "If this email address can be registered, a confirmation message will be sent."));
    }

    /// <summary>Signs in a user whose email address has been confirmed.</summary>
    [HttpPost("login")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType(typeof(AuthenticatedUser), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var user = await authService.LoginAsync(request, cancellationToken);
        if (user is null)
        {
            return Unauthorized(new AuthMessageResponse(
                "The email or password is invalid, or the email address is not confirmed."));
        }

        return Ok(user);
    }

    /// <summary>Confirms the email address using the single-use Identity token.</summary>
    [HttpPost("confirm-email")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType(typeof(AuthMessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(AuthMessageResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ConfirmEmail(
        ConfirmEmailRequest request,
        CancellationToken cancellationToken)
    {
        if (!await authService.ConfirmEmailAsync(request, cancellationToken))
        {
            return BadRequest(new AuthMessageResponse(
                "The confirmation link is invalid, expired, or has already been used."));
        }

        return Ok(new AuthMessageResponse(
            "Email confirmed. You can now sign in to PlayVia."));
    }

    /// <summary>Queues another confirmation message without disclosing account existence.</summary>
    [HttpPost("resend-confirmation")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType(typeof(AuthMessageResponse), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ResendConfirmation(
        ResendConfirmationRequest request,
        CancellationToken cancellationToken)
    {
        await authService.ResendConfirmationEmailAsync(request.Email, cancellationToken);
        return Accepted(new AuthMessageResponse(
            "If an unconfirmed account exists for this email address, a confirmation message will be sent."));
    }

    /// <summary>Returns the current signed-in user's profile.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(AuthenticatedUser), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetCurrentUser(CancellationToken cancellationToken)
    {
        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        var user = await authService.GetUserAsync(userId, cancellationToken);
        return user is null
            ? Unauthorized()
            : Ok(user);
    }

    /// <summary>Ends the current cookie session.</summary>
    [HttpPost("logout")]
    [Authorize]
    [ValidateAntiForgeryToken]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout()
    {
        await authService.SignOutAsync();
        return NoContent();
    }
}

public sealed record AuthMessageResponse(string Message);

public sealed record CsrfTokenResponse(string Token);
