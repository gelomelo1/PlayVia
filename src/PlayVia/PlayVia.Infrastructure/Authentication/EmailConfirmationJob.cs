using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using Hangfire;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using Scriban;

namespace PlayVia.Infrastructure.Authentication;

public sealed class EmailConfirmationJob(
    UserManager<ApplicationUser> userManager,
    IEmailSender emailSender,
    IOptions<EmailConfirmationOptions> options) : IEmailConfirmationJob
{
    private const string Subject = "Confirm your PlayVia email";
    private const string TemplateResourceName =
        "PlayVia.Infrastructure.Authentication.Templates.ConfirmEmail.sbn";

    [Queue("emails")]
    [AutomaticRetry(Attempts = 8)]
    public async Task SendAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || user.EmailConfirmed || string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        if (!Uri.TryCreate(
                options.Value.FrontendBaseUrl,
                UriKind.Absolute,
                out var frontendBaseUri)
            || frontendBaseUri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                "Authentication:EmailConfirmation:FrontendBaseUrl must be an absolute HTTP(S) URL.");
        }

        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var confirmationUrl =
            $"{frontendBaseUri.ToString().TrimEnd('/')}/confirm-email"
            + $"#userId={user.Id:D}&token={encodedToken}";
        var htmlBody = await RenderTemplateAsync(
            HtmlEncoder.Default.Encode(user.DisplayName),
            HtmlEncoder.Default.Encode(confirmationUrl));

        await emailSender.SendHtmlAsync(
            user.Email,
            Subject,
            htmlBody,
            CancellationToken.None);
    }

    private static async Task<string> RenderTemplateAsync(
        string displayName,
        string confirmationUrl)
    {
        await using var stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream(TemplateResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded email template '{TemplateResourceName}' was not found.");
        using var reader = new StreamReader(stream);
        var template = Template.Parse(await reader.ReadToEndAsync());
        if (template.HasErrors)
        {
            throw new InvalidOperationException(
                $"Email confirmation template is invalid: {string.Join("; ", template.Messages)}");
        }

        return template.Render(new
        {
            display_name = displayName,
            confirmation_url = confirmationUrl
        });
    }
}
