using PlayVia.Application.Dtos.Authentication;

namespace PlayVia.Application.Interfaces;

public interface IRegistrationService
{
    Task StartAsync(string email, bool resend, CancellationToken cancellationToken);

    Task<RegistrationVerificationResponse> VerifyAsync(
        VerifyRegistrationRequest request,
        CancellationToken cancellationToken);

    Task<DisplayNameAvailabilityResponse> CheckDisplayNameAsync(
        string displayName,
        CancellationToken cancellationToken);

    Task<RegistrationCompletionResult> CompleteAsync(
        CompleteRegistrationRequest request,
        CancellationToken cancellationToken);
}
