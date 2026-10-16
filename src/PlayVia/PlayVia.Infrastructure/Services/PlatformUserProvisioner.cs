using Microsoft.AspNetCore.Identity;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Validations;

namespace PlayVia.Infrastructure.Services;

public static class PlatformUserProvisioner
{
    public static readonly Guid UserId =
        Guid.Parse("0199EF20-0000-7000-8000-000000000001");

    public static async Task EnsureExistsAsync(
        UserManager<ApplicationUser> userManager,
        string? emailAddress,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(emailAddress))
        {
            throw new InvalidOperationException(
                "Email:Smtp:FromAddress must be configured to provision the PlayVia platform account.");
        }

        var email = emailAddress.Trim();
        var user = await userManager.FindByIdAsync(UserId.ToString());
        if (user is null)
        {
            var existingUser = await userManager.FindByEmailAsync(email);
            if (existingUser is not null)
            {
                throw new InvalidOperationException(
                    $"The configured sender address '{email}' already belongs to a different user. " +
                    "Use a dedicated address for the PlayVia platform account.");
            }

            user = new ApplicationUser
            {
                Id = UserId,
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                DisplayName = "PlayVia",
                NormalizedDisplayName = DisplayNamePolicy.Normalize("PlayVia")
            };

            EnsureSuccess(await userManager.CreateAsync(user));
            return;
        }

        user.UserName = email;
        user.Email = email;
        user.EmailConfirmed = true;
        user.DisplayName = "PlayVia";
        user.NormalizedDisplayName = DisplayNamePolicy.Normalize("PlayVia");

        EnsureSuccess(await userManager.UpdateAsync(user));
    }

    private static void EnsureSuccess(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            var errors = string.Join(
                "; ",
                result.Errors.Select(error => $"{error.Code}: {error.Description}"));
            throw new InvalidOperationException(
                $"Failed to provision the PlayVia platform account: {errors}");
        }
    }
}
