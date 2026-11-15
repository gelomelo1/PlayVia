using System.Text.RegularExpressions;

namespace PlayVia.Domain.Validations;

// Names of server content (mod files and worlds) that PlayVia places in a
// server's persistent storage. Names become a single path segment below a
// directory resolved by the adapter, so they may never contain separators,
// dot segments or control characters. Game rules (such as a required file
// extension) come from the game's adapter.
public static partial class ServerContentNamePolicy
{
    public const int MaxModFileNameLength = 128;
    public const int MaxWorldNameLength = 48;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._+\-]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex FileNamePattern();

    // A file extension such as ".pak": a dot and 1-16 letters or digits.
    [GeneratedRegex(@"^\.[A-Za-z0-9]{1,16}$", RegexOptions.CultureInvariant)]
    private static partial Regex ExtensionPattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]{0,47}$", RegexOptions.CultureInvariant)]
    private static partial Regex WorldNamePattern();

    // A safe file name that, when the game requires one, ends with the
    // extension (case-sensitive) and has a name before it.
    public static bool IsValidModFileName(string? name, string? requiredExtension) =>
        name is not null &&
        FileNamePattern().IsMatch(name) &&
        !name.Contains("..", StringComparison.Ordinal) &&
        (requiredExtension is null ||
         ExtensionPattern().IsMatch(requiredExtension) &&
         name.Length > requiredExtension.Length &&
         name.EndsWith(requiredExtension, StringComparison.Ordinal));

    public static bool IsValidWorldName(string? name) =>
        name is not null && WorldNamePattern().IsMatch(name);
}
