using PlayVia.Application.Dtos.Authentication;

namespace PlayVia.Application.Interfaces;

public interface IAuthService
{
    Task<RegistrationResult> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken);

    Task<AuthenticatedUser?> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken);

    Task<bool> ConfirmEmailAsync(
        ConfirmEmailRequest request,
        CancellationToken cancellationToken);

    Task ResendConfirmationEmailAsync(
        string email,
        CancellationToken cancellationToken);

    Task SignOutAsync();

    Task<AuthenticatedUser?> GetUserAsync(
        Guid userId,
        CancellationToken cancellationToken);
}
