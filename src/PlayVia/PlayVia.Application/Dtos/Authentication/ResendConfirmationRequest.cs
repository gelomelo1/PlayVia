using System.ComponentModel.DataAnnotations;

namespace PlayVia.Application.Dtos.Authentication;

public sealed class ResendConfirmationRequest
{
    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Email { get; init; } = string.Empty;
}
