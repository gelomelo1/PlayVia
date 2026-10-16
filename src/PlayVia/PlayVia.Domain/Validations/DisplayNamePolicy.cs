using System.Text.RegularExpressions;

namespace PlayVia.Domain.Validations;

public static partial class DisplayNamePolicy
{
    [GeneratedRegex("^[A-Za-z0-9_-]{3,32}$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidDisplayName();

    public static bool IsValid(string displayName) =>
        ValidDisplayName().IsMatch(displayName.Trim());

    public static string Normalize(string displayName) =>
        displayName.Trim().ToUpperInvariant();
}
