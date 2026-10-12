using System.ComponentModel.DataAnnotations;

namespace PlayVia.Application.Dtos.Authentication;

public sealed class ConfirmEmailRequest
{
    [Required]
    public Guid UserId { get; init; }

    [Required]
    public string Token { get; init; } = string.Empty;
}
