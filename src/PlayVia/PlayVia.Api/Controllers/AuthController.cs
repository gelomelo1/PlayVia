using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PlayVia.Application.Dtos.Authentication;
using PlayVia.Application.Interfaces;

namespace PlayVia.Api.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AuthController(
    IAuthService authService,
    IRegistrationService registrationService,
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

    /// <summary>Begins registration and sends a neutral verification response.</summary>
    [HttpPost("registration/start")]
    [EnableRateLimiting("registration-start")]
    [ProducesResponseType(typeof(RegistrationMessageResponse), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> StartRegistration(
        StartRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        await registrationService.StartAsync(request.Email, resend: false, cancellationToken);
        return Accepted(new RegistrationMessageResponse(
            "If this email address is eligible for registration, we will send a link to continue."));
    }

    /// <summary>Read-only validation of a pending registration token.</summary>
    [HttpPost("registration/verify")]
    [EnableRateLimiting("registration-verify")]
    [ProducesResponseType(typeof(RegistrationVerificationResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> VerifyRegistration(
        VerifyRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await registrationService.VerifyAsync(request, cancellationToken));
    }

    /// <summary>Completes registration with a verified email and unique display name.</summary>
    [HttpPost("registration/complete")]
    [EnableRateLimiting("registration-complete")]
    [ProducesResponseType(typeof(RegistrationMessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(RegistrationMessageResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CompleteRegistration(
        CompleteRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await registrationService.CompleteAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            return BadRequest(new RegistrationMessageResponse(result.Error ?? "Registration could not be completed."));
        }

        return Ok(new RegistrationMessageResponse(
            "Your account is ready. You can now sign in."));
    }

    /// <summary>Requests a replacement email without disclosing account existence.</summary>
    [HttpPost("registration/resend")]
    [EnableRateLimiting("registration-resend")]
    [ProducesResponseType(typeof(RegistrationMessageResponse), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ResendRegistration(
        StartRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        await registrationService.StartAsync(request.Email, resend: true, cancellationToken);
        return Accepted(new RegistrationMessageResponse(
            "If this email address is eligible for registration, we will send a link to continue."));
    }

    /// <summary>Requests a password reset link without disclosing account existence.</summary>
    [HttpPost("password/forgot")]
    [EnableRateLimiting("password-reset-request")]
    [ProducesResponseType(typeof(AuthMessageResponse), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> RequestPasswordReset(
        RequestPasswordResetRequest request,
        CancellationToken cancellationToken)
    {
        await authService.RequestPasswordResetAsync(request.Email, cancellationToken);
        return Accepted(new AuthMessageResponse(
            "If an account exists for this email address, we will send a password reset link."));
    }

    /// <summary>Sets a new password using a link sent to the account email address.</summary>
    [HttpPost("password/reset")]
    [EnableRateLimiting("password-reset-complete")]
    [ProducesResponseType(typeof(AuthMessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword(
        ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var succeeded = await authService.ResetPasswordAsync(request, cancellationToken);
        if (!succeeded)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Password reset failed",
                Detail = "The reset link is invalid or expired, or the new password does not meet the password requirements."
            });
        }

        return Ok(new AuthMessageResponse(
            "Your password has been reset. You can now sign in."));
    }

    /// <summary>Checks whether a public display name is available.</summary>
    [HttpGet("display-name/availability")]
    [EnableRateLimiting("display-name-availability")]
    [ProducesResponseType(typeof(DisplayNameAvailabilityResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> CheckDisplayNameAvailability(
        [FromQuery] string displayName,
        CancellationToken cancellationToken)
    {
        return Ok(await registrationService.CheckDisplayNameAsync(displayName, cancellationToken));
    }

    /// <summary>Signs in a user whose email address has been confirmed.</summary>
    [HttpPost("login")]
    [EnableRateLimiting("login")]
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

/// <summary>Message returned by authentication endpoints.</summary>
public sealed record AuthMessageResponse(string Message);

/// <summary>Antiforgery request token.</summary>
public sealed record CsrfTokenResponse(string Token);
