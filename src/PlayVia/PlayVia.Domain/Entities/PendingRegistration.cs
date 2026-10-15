namespace PlayVia.Domain.Entities;

public sealed class PendingRegistration
{
    public static readonly TimeSpan VerificationLifetime = TimeSpan.FromHours(24);
    public static readonly TimeSpan RegistrationLifetime = TimeSpan.FromDays(7);

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string Email { get; set; }

    public required string NormalizedEmail { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public required byte[] VerificationTokenHash { get; set; }

    public required string ProtectedVerificationToken { get; set; }

    public DateTimeOffset VerificationTokenExpiresAt { get; set; }

    public DateTimeOffset? LastVerificationEmailAt { get; set; }

    public int VerificationEmailCount { get; set; }

    public DateTimeOffset EmailCountWindowStartedAt { get; set; }

    public int TokenVersion { get; set; }

    public bool IsRegistrationExpired(DateTimeOffset now) =>
        CreatedAt <= now - RegistrationLifetime;

    public bool IsVerificationTokenExpired(DateTimeOffset now) =>
        VerificationTokenExpiresAt <= now;
}
