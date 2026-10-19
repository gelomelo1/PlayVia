using System.Text;
using Hangfire;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Authentication;
using PlayVia.Application.Interfaces;
using PlayVia.Infrastructure.Authentication;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Services;

public sealed class IdentityAuthService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IBackgroundJobClient backgroundJobClient,
    IDataProtectionProvider dataProtectionProvider,
    ILogger<IdentityAuthService> logger) : IAuthService
{
    private readonly IDataProtector resetTokenProtector =
        dataProtectionProvider.CreateProtector("PlayVia.PasswordResetEmailToken.v1");

    public async Task<AuthenticatedUser?> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var result = await signInManager.PasswordSignInAsync(
            request.Email,
            request.Password,
            isPersistent: false,
            lockoutOnFailure: true);

        if (!result.Succeeded)
        {
            return null;
        }

        var user = await userManager.FindByEmailAsync(request.Email)
            ?? throw new InvalidOperationException(
                "Identity signed in a user that could not be loaded by email.");

        return new AuthenticatedUser(
            user.Id,
            user.Email ?? string.Empty,
            user.DisplayName,
            user.CreatedAt);
    }

    public async Task RequestPasswordResetAsync(
        string email,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await userManager.FindByEmailAsync(email);
        if (user is null
            || user.Id == PlatformUserProvisioner.UserId
            || !user.EmailConfirmed
            || string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var protectedToken = resetTokenProtector.Protect(token);
        backgroundJobClient.Enqueue<IPasswordResetEmailJob>(
            job => job.SendAsync(user.Id, protectedToken, CancellationToken.None));
    }

    public async Task<bool> ResetPasswordAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Token));
        }
        catch (FormatException)
        {
            return false;
        }

        var user = await userManager.FindByIdAsync(request.UserId.ToString());
        if (user is null
            || user.Id == PlatformUserProvisioner.UserId
            || !user.EmailConfirmed)
        {
            return false;
        }

        var result = await userManager.ResetPasswordAsync(user, token, request.Password);
        if (!result.Succeeded)
        {
            return false;
        }

        try
        {
            var jobId = backgroundJobClient.Enqueue<IPasswordChangedEmailJob>(
                job => job.SendAsync(user.Id, CancellationToken.None));
            if (string.IsNullOrWhiteSpace(jobId))
            {
                logger.LogError(
                    "Password changed for user {UserId}, but the security notification was not queued.",
                    user.Id);
            }
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Password changed for user {UserId}, but the security notification could not be queued.",
                user.Id);
        }

        return true;
    }

    public async Task SignOutAsync()
    {
        await signInManager.SignOutAsync();
    }

    public async Task<AuthenticatedUser?> GetUserAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByIdAsync(userId.ToString());
        return user is null
            ? null
            : new AuthenticatedUser(
                user.Id,
                user.Email ?? string.Empty,
                user.DisplayName,
                user.CreatedAt);
    }
}
