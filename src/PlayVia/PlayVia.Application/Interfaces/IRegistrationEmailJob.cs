namespace PlayVia.Application.Interfaces;

public interface IRegistrationEmailJob
{
    Task SendAsync(Guid registrationId, int tokenVersion, CancellationToken cancellationToken);
}
