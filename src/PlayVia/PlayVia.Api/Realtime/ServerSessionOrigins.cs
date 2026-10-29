using PlayVia.Application.Dtos.Servers;

namespace PlayVia.Api.Realtime;

// Protects session upgrades against cross-site WebSocket hijacking: a
// browser always sends Origin with a WebSocket handshake, and only the API's
// own origin (and explicitly configured origins) may open a session with the
// user's cookie.
public static class ServerSessionOrigins
{
    public static bool IsAllowed(HttpContext context, ServerSessionOptions options)
    {
        var origin = context.Request.Headers.Origin.ToString();
        if (string.IsNullOrEmpty(origin) || !Uri.TryCreate(origin, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var normalized = uri.GetLeftPart(UriPartial.Authority);
        var own = $"{context.Request.Scheme}://{context.Request.Host.Value}";
        return string.Equals(normalized, own, StringComparison.OrdinalIgnoreCase) ||
               options.AllowedOrigins.Any(allowed =>
                   string.Equals(allowed.TrimEnd('/'), normalized, StringComparison.OrdinalIgnoreCase));
    }
}
