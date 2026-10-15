using System.Reflection;
using System.Text.Encodings.Web;
using Hangfire;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PlayVia.Application.Interfaces;
using PlayVia.Infrastructure.Persistence;
using Scriban;

namespace PlayVia.Infrastructure.Authentication;

public sealed class RegistrationEmailJob(
    PlayViaDbContext database,
    IDataProtectionProvider dataProtectionProvider,
    IEmailSender emailSender,
    IOptions<EmailConfirmationOptions> options) : IRegistrationEmailJob
{
    private const string TemplateResourceName =
        "PlayVia.Infrastructure.Authentication.Templates.RegistrationVerification.sbn";
    private readonly IDataProtector tokenProtector =
        dataProtectionProvider.CreateProtector("PlayVia.RegistrationEmailToken.v1");

    [Queue("emails")]
    [AutomaticRetry(Attempts = 8)]
    public async Task SendAsync(
        Guid registrationId,
        int tokenVersion,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(
            cancellationToken);
        var pending = await database.PendingRegistrations
            .FromSqlInterpolated(
                $"SELECT * FROM \"PendingRegistrations\" WHERE \"Id\" = {registrationId} FOR UPDATE")
            .SingleOrDefaultAsync(
                cancellationToken);
        if (pending is null)
        {
            if (registrationId == Guid.Empty)
            {
                return;
            }

            var completed = await database.Users
                .AnyAsync(user => user.CompletedRegistrationId == registrationId, cancellationToken);
            if (completed)
            {
                return;
            }

            throw new InvalidOperationException(
                "The pending registration is not yet visible; the job will retry.");
        }

        if (pending.TokenVersion != tokenVersion
            || pending.IsRegistrationExpired(DateTimeOffset.UtcNow)
            || pending.IsVerificationTokenExpired(DateTimeOffset.UtcNow))
        {
            return;
        }

        if (!Uri.TryCreate(options.Value.FrontendBaseUrl, UriKind.Absolute, out var frontendUri)
            || frontendUri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                "Authentication:EmailConfirmation:FrontendBaseUrl must be an absolute HTTP(S) URL.");
        }

        var token = tokenProtector.Unprotect(pending.ProtectedVerificationToken);
        var link =
            $"{frontendUri.ToString().TrimEnd('/')}/complete-registration"
            + $"#registrationId={pending.Id:D}&token={WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(token))}";
        var html = await RenderTemplateAsync(HtmlEncoder.Default.Encode(link));
        await emailSender.SendHtmlAsync(
            pending.Email,
            "Continue your PlayVia registration",
            html,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task<string> RenderTemplateAsync(string verificationUrl)
    {
        await using var stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream(TemplateResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded email template '{TemplateResourceName}' was not found.");
        using var reader = new StreamReader(stream);
        var template = Template.Parse(await reader.ReadToEndAsync());
        if (template.HasErrors)
        {
            throw new InvalidOperationException("The registration verification email template is invalid.");
        }

        return template.Render(new { verification_url = verificationUrl });
    }
}
