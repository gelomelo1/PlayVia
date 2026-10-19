using System.Reflection;
using Hangfire;
using Microsoft.AspNetCore.Identity;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using Scriban;

namespace PlayVia.Infrastructure.Authentication;

public sealed class PasswordChangedEmailJob(
    UserManager<ApplicationUser> userManager,
    IEmailSender emailSender) : IPasswordChangedEmailJob
{
    private const string TemplateResourceName =
        "PlayVia.Infrastructure.Authentication.Templates.PasswordChanged.sbn";

    [Queue("emails")]
    [AutomaticRetry(Attempts = 8)]
    public async Task SendAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.EmailConfirmed || string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        var html = await RenderTemplateAsync();
        await emailSender.SendHtmlAsync(
            user.Email,
            "Your PlayVia password was changed",
            html,
            cancellationToken);
    }

    private static async Task<string> RenderTemplateAsync()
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
                "The password change notification email template is invalid.");
        }

        return template.Render();
    }
}
