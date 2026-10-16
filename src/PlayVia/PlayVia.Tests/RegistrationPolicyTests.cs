using System.ComponentModel.DataAnnotations;
using PlayVia.Application.Dtos.Authentication;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Validations;

namespace PlayVia.Tests;

public sealed class RegistrationPolicyTests
{
    [Theory]
    [InlineData("Gellert", true)]
    [InlineData("gellert_42", true)]
    [InlineData("ab", false)]
    [InlineData("name with spaces", false)]
    [InlineData("name@example.com", false)]
    public void DisplayNamePolicyValidatesThePublicNameFormat(
        string displayName,
        bool expected)
    {
        Assert.Equal(expected, DisplayNamePolicy.IsValid(displayName));
    }

    [Fact]
    public void DisplayNameNormalizationIsCaseInsensitiveAndTrimsWhitespace()
    {
        Assert.Equal(
            DisplayNamePolicy.Normalize("  Gellert "),
            DisplayNamePolicy.Normalize("GELLERT"));
    }

    [Fact]
    public void PendingRegistrationExpiresAtSevenDaysButNotBefore()
    {
        var createdAt = DateTimeOffset.Parse("2026-10-15T03:00:00Z");
        var pending = CreatePending(createdAt);

        Assert.False(pending.IsRegistrationExpired(createdAt.AddDays(7).AddTicks(-1)));
        Assert.True(pending.IsRegistrationExpired(createdAt.AddDays(7)));
    }

    [Fact]
    public void VerificationTokenExpiresAtTwentyFourHoursButNotBefore()
    {
        var issuedAt = DateTimeOffset.Parse("2026-10-15T03:00:00Z");
        var pending = CreatePending(issuedAt);
        pending.VerificationTokenExpiresAt = issuedAt.Add(PendingRegistration.VerificationLifetime);

        Assert.False(pending.IsVerificationTokenExpired(pending.VerificationTokenExpiresAt.AddTicks(-1)));
        Assert.True(pending.IsVerificationTokenExpired(pending.VerificationTokenExpiresAt));
    }

    [Theory]
    [InlineData("StrongPassword123!", true)]
    [InlineData("short", false)]
    [InlineData("lowercasepassword123!", false)]
    public void CompleteRegistrationValidatesIdentityPasswordRequirements(
        string password,
        bool expected)
    {
        var request = new CompleteRegistrationRequest
        {
            RegistrationId = Guid.NewGuid(),
            Token = new string('a', 32),
            DisplayName = "Gellert",
            Password = password
        };
        var results = new List<ValidationResult>();
        var valid = Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            results,
            validateAllProperties: true);

        Assert.Equal(expected, valid);
    }

    [Theory]
    [InlineData("StrongPassword123!", true)]
    [InlineData("short", false)]
    [InlineData("lowercasepassword123!", false)]
    public void PasswordResetValidatesIdentityPasswordRequirements(
        string password,
        bool expected)
    {
        var request = new ResetPasswordRequest
        {
            UserId = Guid.NewGuid(),
            Token = "encoded-token",
            Password = password
        };
        var results = new List<ValidationResult>();
        var valid = Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            results,
            validateAllProperties: true);

        Assert.Equal(expected, valid);
    }

    private static PendingRegistration CreatePending(DateTimeOffset createdAt) =>
        new()
        {
            Email = "user@example.test",
            NormalizedEmail = "USER@EXAMPLE.TEST",
            CreatedAt = createdAt,
            VerificationTokenHash = new byte[32],
            ProtectedVerificationToken = "protected",
            VerificationTokenExpiresAt = createdAt.Add(PendingRegistration.VerificationLifetime),
            EmailCountWindowStartedAt = createdAt
        };
}
