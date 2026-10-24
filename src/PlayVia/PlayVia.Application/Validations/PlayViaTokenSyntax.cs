using System.Text.RegularExpressions;

namespace PlayVia.Application.Validations;

// The one authoritative PlayVia token grammar:
//   token      = "{{" identifier "}}"
//   identifier = "playvia." name
//   name       = ASCII letter, then ASCII letters, digits, '_' or '-'
// Matching is case-sensitive and allows no whitespace. A single backslash
// immediately before "{{playvia." escapes the token into literal text.
public static partial class PlayViaTokenSyntax
{
    public const string Prefix = "playvia.";
    public const string Open = "{{";
    public const string Close = "}}";
    public const char Escape = '\\';
    public const int MaxIdentifierLength = 100;

    public const string TokenSyntaxDescription = "{{playvia.<name>}}";
    public const string EscapeSyntaxDescription = "\\{{playvia.<name>}}";

    [GeneratedRegex(
        "^playvia\\.[A-Za-z][A-Za-z0-9_-]*$",
        RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierPattern();

    public static bool IsValidIdentifier(string? identifier) =>
        identifier is { Length: > 0 and <= MaxIdentifierLength } &&
        IdentifierPattern().IsMatch(identifier);

    public static bool IsNameStart(byte value) =>
        value is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z';

    public static bool IsNamePart(byte value) =>
        IsNameStart(value) ||
        value is >= (byte)'0' and <= (byte)'9' or (byte)'_' or (byte)'-';

    public static string Display(string identifier) => Open + identifier + Close;
}
