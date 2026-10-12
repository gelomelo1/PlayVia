namespace PlayVia.Application.Dtos.Authentication;

public sealed record RegistrationResult(
    bool Succeeded,
    IReadOnlyList<string> Errors);

public sealed record AuthenticatedUser(
    Guid Id,
    string Email,
    string DisplayName,
    DateTimeOffset CreatedAt);
