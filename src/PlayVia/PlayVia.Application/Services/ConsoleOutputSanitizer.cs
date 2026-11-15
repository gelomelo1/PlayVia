using System.Text;
using System.Text.RegularExpressions;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

// Makes untrusted game or container output safe to display as text: removes
// the game's formatting codes (through its adapter), ANSI escape sequences and
// control characters other than line breaks and tabs, and bounds the length.
public static partial class ConsoleOutputSanitizer
{
    [GeneratedRegex(@"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(?:\x07|\x1B\\)|[@-Z\\-_])", RegexOptions.CultureInvariant)]
    private static partial Regex AnsiEscapePattern();

    public static string Sanitize(string text, int maxCharacters, IGameAdapter? game, bool trimEnd = true) =>
        Sanitize(text, maxCharacters, game is null ? null : game.RemoveFormatting, trimEnd);

    // removeFormatting is the game's IGameAdapter.RemoveFormatting, when known.
    public static string Sanitize(
        string text,
        int maxCharacters,
        Func<string, string>? removeFormatting = null,
        bool trimEnd = true)
    {
        var clean = AnsiEscapePattern().Replace(removeFormatting?.Invoke(text) ?? text, string.Empty);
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
