using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using PlayVia.Application.Interfaces;
using PlayVia.Infrastructure.Authentication;

namespace PlayVia.Infrastructure.Services;

public sealed class SmtpEmailSender(
    IOptions<SmtpEmailOptions> options) : IEmailSender
{
    public async Task SendHtmlAsync(
        string recipient,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.Host)
            || string.IsNullOrWhiteSpace(settings.FromAddress))
        {
            throw new InvalidOperationException(
                "Email:Smtp:Host and Email:Smtp:FromAddress must be configured to send email.");
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
        message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        using var client = new SmtpClient();
        client.CheckCertificateRevocation = settings.CheckCertificateRevocation;
        var socketOptions = settings.UseSsl
            ? SecureSocketOptions.SslOnConnect
            : SecureSocketOptions.StartTls;
        await client.ConnectAsync(settings.Host, settings.Port, socketOptions, cancellationToken);

        if (!string.IsNullOrWhiteSpace(settings.Username))
        {
            if (string.IsNullOrEmpty(settings.Password))
            {
                throw new InvalidOperationException(
                    "Email:Smtp:Password must be configured when Email:Smtp:Username is set.");
            }

            await client.AuthenticateAsync(
                settings.Username,
                settings.Password,
                cancellationToken);
        }

        await client.SendAsync(message, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}
