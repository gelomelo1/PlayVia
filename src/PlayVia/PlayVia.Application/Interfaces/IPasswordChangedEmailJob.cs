namespace PlayVia.Application.Interfaces;

public interface IPasswordChangedEmailJob
{
    Task SendAsync(
        Guid userId,
        CancellationToken cancellationToken);
}
