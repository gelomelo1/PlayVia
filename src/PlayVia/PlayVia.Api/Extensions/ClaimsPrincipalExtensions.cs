using System.Security.Claims;

namespace PlayVia.Api.Extensions;

public static class ClaimsPrincipalExtensions
{
    // The signed-in user's ID; null when the claim is missing or malformed.
    public static Guid? GetUserId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : null;
}
