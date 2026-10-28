using System.Text.RegularExpressions;

namespace PlayVia.Domain.Validations;

// Names of server content (mod files and worlds) that PlayVia places in a
// server's persistent storage. Names become a single path segment below a
// directory resolved by the adapter, so they may never contain separators,
// dot segments or control characters.
public static partial class ServerContentNamePolicy
{
    public const int MaxModFileNameLength = 128;
    public const int MaxWorldNameLength = 48;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._+\-]{0,122}\.jar$", RegexOptions.CultureInvariant)]
    private static partial Regex ModFileNamePattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]{0,47}$", RegexOptions.CultureInvariant)]
    private static partial Regex WorldNamePattern();

    public static bool IsValidModFileName(string? name) =>
        name is not null && ModFileNamePattern().IsMatch(name) && !name.Contains("..", StringComparison.Ordinal);

    public static bool IsValidWorldName(string? name) =>
        name is not null && WorldNamePattern().IsMatch(name);
}
