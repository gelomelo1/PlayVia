namespace PlayVia.Application.Dtos.Authentication;

public sealed record AuthenticatedUser(
    Guid Id,
    string Email,
    string DisplayName,
    DateTimeOffset CreatedAt);
