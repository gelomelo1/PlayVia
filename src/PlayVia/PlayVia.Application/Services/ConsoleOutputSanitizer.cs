using System.Text;
using System.Text.RegularExpressions;

namespace PlayVia.Application.Services;

// Makes untrusted game or container output safe to display as text: removes
// Minecraft formatting codes, ANSI escape sequences and control characters
// other than line breaks and tabs, and bounds the length.
public static partial class ConsoleOutputSanitizer
{
    [GeneratedRegex("§.", RegexOptions.CultureInvariant)]
    private static partial Regex FormattingCodePattern();

    [GeneratedRegex(@"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(?:\x07|\x1B\\)|[@-Z\\-_])", RegexOptions.CultureInvariant)]
    private static partial Regex AnsiEscapePattern();

    public static string Sanitize(string text, int maxCharacters, bool trimEnd = true, bool gameFormatting = true)
    {
        var clean = AnsiEscapePattern().Replace(
            gameFormatting ? FormattingCodePattern().Replace(text, string.Empty) : text,
            string.Empty);
        var builder = new StringBuilder(Math.Min(clean.Length, maxCharacters));
        foreach (var character in clean)
        {
            if (builder.Length >= maxCharacters)
            {
                break;
            }

            if (character is '\n' or '\t' || !char.IsControl(character))
            {
                builder.Append(character);
            }
        }

        var result = builder.ToString();
        return trimEnd ? result.TrimEnd() : result;
    }
}
