namespace PlayVia.Application.Interfaces;

public interface IPendingRegistrationCleanupJob
{
    Task ExecuteAsync(CancellationToken cancellationToken);
}
