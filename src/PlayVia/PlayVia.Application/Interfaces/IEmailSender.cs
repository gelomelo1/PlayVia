namespace PlayVia.Application.Interfaces;

public interface IEmailSender
{
    Task SendHtmlAsync(
        string recipient,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken);
}
