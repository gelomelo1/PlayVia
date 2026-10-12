namespace PlayVia.Infrastructure.Authentication;

public interface IEmailConfirmationJob
{
    Task SendAsync(Guid userId);
}
