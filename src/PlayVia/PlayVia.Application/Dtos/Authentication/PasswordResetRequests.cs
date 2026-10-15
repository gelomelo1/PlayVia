using System.ComponentModel.DataAnnotations;

namespace PlayVia.Application.Dtos.Authentication;

/// <summary>Requests a password reset link for an email address.</summary>
public sealed record RequestPasswordResetRequest
{
    /// <summary>Email address associated with the account.</summary>
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }
}

/// <summary>Replaces an account password using a reset token.</summary>
public sealed record ResetPasswordRequest
{
    /// <summary>Identifier of the account receiving the password reset.</summary>
    [Required]
    public required Guid UserId { get; init; }

    /// <summary>Encoded bearer token received in the reset email.</summary>
    [Required, MinLength(1), MaxLength(4096)]
    public required string Token { get; init; }

    /// <summary>New password meeting the configured Identity password policy.</summary>
    [Required]
    [RegularExpression(
        @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z0-9]).{12,128}$",
        ErrorMessage = "Password must be 12-128 characters and include lowercase, uppercase, numeric, and special characters.")]
    public required string Password { get; init; }
}
