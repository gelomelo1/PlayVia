namespace PlayVia.Application.Interfaces;

public interface IPasswordResetEmailJob
{
    Task SendAsync(
        Guid userId,
        string protectedToken,
        CancellationToken cancellationToken);
}
