using PlayVia.Application.Dtos.Authentication;

namespace PlayVia.Application.Interfaces;

public interface IAuthService
{
    Task<AuthenticatedUser?> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken);

    Task RequestPasswordResetAsync(
        string email,
        CancellationToken cancellationToken);

    Task<bool> ResetPasswordAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken);

    Task SignOutAsync();

    Task<AuthenticatedUser?> GetUserAsync(
        Guid userId,
        CancellationToken cancellationToken);
}
