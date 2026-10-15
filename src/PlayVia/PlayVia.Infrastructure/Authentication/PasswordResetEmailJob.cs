using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using Hangfire;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using Scriban;

namespace PlayVia.Infrastructure.Authentication;

public sealed class PasswordResetEmailJob(
    UserManager<ApplicationUser> userManager,
    IDataProtectionProvider dataProtectionProvider,
    IEmailSender emailSender,
    IOptions<EmailConfirmationOptions> options) : IPasswordResetEmailJob
{
    private const string TemplateResourceName =
        "PlayVia.Infrastructure.Authentication.Templates.PasswordReset.sbn";
    private readonly IDataProtector tokenProtector =
        dataProtectionProvider.CreateProtector("PlayVia.PasswordResetEmailToken.v1");

    [Queue("emails")]
    [AutomaticRetry(Attempts = 8)]
    public async Task SendAsync(
        Guid userId,
        string protectedToken,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.EmailConfirmed || string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        if (!Uri.TryCreate(options.Value.FrontendBaseUrl, UriKind.Absolute, out var frontendUri)
            || frontendUri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                "Authentication:EmailConfirmation:FrontendBaseUrl must be an absolute HTTP(S) URL.");
        }

        var token = tokenProtector.Unprotect(protectedToken);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var link =
            $"{frontendUri.ToString().TrimEnd('/')}/reset-password"
            + $"#userId={user.Id:D}&token={encodedToken}";
        var html = await RenderTemplateAsync(HtmlEncoder.Default.Encode(link));
        await emailSender.SendHtmlAsync(
            user.Email,
            "Reset your PlayVia password",
            html,
            cancellationToken);
    }

    private static async Task<string> RenderTemplateAsync(string resetUrl)
    {
        await using var stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream(TemplateResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded email template '{TemplateResourceName}' was not found.");
        using var reader = new StreamReader(stream);
        var template = Template.Parse(await reader.ReadToEndAsync());
        if (template.HasErrors)
        {
            throw new InvalidOperationException("The password reset email template is invalid.");
        }

        return template.Render(new { reset_url = resetUrl });
    }
}
