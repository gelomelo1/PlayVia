using System.ComponentModel.DataAnnotations;

namespace PlayVia.Application.Dtos.Authentication;

/// <summary>Starts a registration using an email address only.</summary>
public sealed record StartRegistrationRequest
{
    /// <summary>Email address to verify.</summary>
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }
}

/// <summary>Validates an email verification token without consuming it.</summary>
public sealed record VerifyRegistrationRequest
{
    /// <summary>Identifier of the pending registration.</summary>
    [Required]
    public required Guid RegistrationId { get; init; }

    /// <summary>Random bearer token received in the verification email.</summary>
    [Required, MinLength(32), MaxLength(128)]
    public required string Token { get; init; }
}

/// <summary>Completes a verified registration.</summary>
public sealed record CompleteRegistrationRequest
{
    /// <summary>Identifier of the pending registration.</summary>
    [Required]
    public required Guid RegistrationId { get; init; }

    /// <summary>Random bearer token received in the verification email.</summary>
    [Required, MinLength(32), MaxLength(128)]
    public required string Token { get; init; }

    /// <summary>Unique public display name.</summary>
    [Required, StringLength(32, MinimumLength = 3)]
    [RegularExpression("^[A-Za-z0-9_-]+$",
        ErrorMessage = "Use 3-32 letters, numbers, underscores, or hyphens.")]
    public required string DisplayName { get; init; }

    /// <summary>Password meeting the configured Identity password policy.</summary>
    [Required]
    [RegularExpression(
        @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z0-9]).{12,128}$",
        ErrorMessage = "Password must be 12-128 characters and include lowercase, uppercase, numeric, and special characters.")]
    public required string Password { get; init; }
}

/// <summary>Reports whether a registration link may be used.</summary>
public sealed record RegistrationVerificationResponse(bool IsValid, string? Status);

/// <summary>Reports the format and current availability of a public display name.</summary>
public sealed record DisplayNameAvailabilityResponse(bool IsValid, bool IsAvailable, string? Message);

/// <summary>Reports the outcome of account creation.</summary>
public sealed record RegistrationCompletionResult(bool Succeeded, string? Error);

/// <summary>Neutral message returned by registration endpoints.</summary>
public sealed record RegistrationMessageResponse(string Message);
