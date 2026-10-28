using System.Globalization;
using System.Text.RegularExpressions;

namespace PlayVia.Application.Services.Adapters.Minecraft;

public sealed record MinecraftPlayerList(int Online, int Max, IReadOnlyList<string> Names);

public sealed record MinecraftTickStatus(double? TargetTickRate, double? AverageTickMilliseconds, bool Frozen)
{
    // Effective ticks per second: the target rate while the server keeps up,
    // otherwise the rate its average tick time allows. A frozen game does not tick.
    public double? TicksPerSecond =>
        Frozen ? 0
        : TargetTickRate is { } target && AverageTickMilliseconds is { } mspt
            ? Math.Round(mspt <= 0 ? target : Math.Min(target, 1000 / mspt), 2)
            : null;
}

// Parses the English feedback of vanilla commands as returned through RCON.
// Unrecognized output yields null so callers report the value as unavailable
// instead of guessing.
public static partial class MinecraftConsoleParser
{
    public const int MaxPlayerNames = 200;

    [GeneratedRegex(@"There are (\d+) (?:of a max of|/) ?(\d+) players online:?(.*)", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex ListPattern();

    [GeneratedRegex(@"Target tick rate:\s*([0-9]+(?:\.[0-9]+)?)", RegexOptions.CultureInvariant)]
    private static partial Regex TargetRatePattern();

    [GeneratedRegex(@"Average time per tick:\s*([0-9]+(?:\.[0-9]+)?)\s*ms", RegexOptions.CultureInvariant)]
    private static partial Regex AverageTickPattern();

    [GeneratedRegex(@"Test passed, count:\s*(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex CountPattern();

    [GeneratedRegex("§.", RegexOptions.CultureInvariant)]
    private static partial Regex FormattingCodePattern();

    [GeneratedRegex("^[A-Za-z0-9_]{1,16}$", RegexOptions.CultureInvariant)]
    private static partial Regex PlayerNamePattern();

    public static MinecraftPlayerList? ParseList(string output)
    {
        var match = ListPattern().Match(Clean(output));
        if (!match.Success ||
            !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var online) ||
            !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var max))
        {
            return null;
        }

        // Only well-formed player names are returned; anything else is dropped.
        var names = match.Groups[3].Value
            .Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.Split(' ', 2)[0])
            .Where(name => PlayerNamePattern().IsMatch(name))
            .Distinct(StringComparer.Ordinal)
            .Take(MaxPlayerNames)
            .ToArray();
        return new MinecraftPlayerList(online, max, names);
    }

    public static MinecraftTickStatus? ParseTickQuery(string output)
    {
        var text = Clean(output);
        var frozen = text.Contains("The game is frozen", StringComparison.Ordinal);
        var target = Number(TargetRatePattern().Match(text));
        var average = Number(AverageTickPattern().Match(text));
        return target is null && average is null && !frozen
            ? null
            : new MinecraftTickStatus(target, average, frozen);
    }

    public static int? ParseEntityCount(string output)
    {
        var text = Clean(output);
        var match = CountPattern().Match(text);
        if (match.Success &&
            int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var count))
        {
            return count;
        }

        // "Test failed" means no entity matched the selector.
        return text.Trim().StartsWith("Test failed", StringComparison.Ordinal) ? 0 : null;
    }

    private static double? Number(Match match) =>
        match.Success &&
        double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private static string Clean(string output) => FormattingCodePattern().Replace(output, string.Empty);
}
