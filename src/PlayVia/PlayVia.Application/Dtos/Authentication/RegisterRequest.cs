using System.ComponentModel.DataAnnotations;

namespace PlayVia.Application.Dtos.Authentication;

public sealed class RegisterRequest
{
    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Email { get; init; } = string.Empty;

    [Required]
    [StringLength(160, MinimumLength = 1)]
    public string DisplayName { get; init; } = string.Empty;

    [Required]
    [RegularExpression(
        @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z0-9]).{12,128}$",
        ErrorMessage = "Password must be 12-128 characters and include lowercase, uppercase, numeric, and special characters.")]
    public string Password { get; init; } = string.Empty;
}
