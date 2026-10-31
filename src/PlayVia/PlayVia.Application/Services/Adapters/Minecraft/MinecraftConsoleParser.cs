using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PlayVia.Application.Dtos.Adapters;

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

    // "Test passed, count: 9" (1.21.1) and "Test passed. Count: 16" (26.3).
    [GeneratedRegex(@"Test passed[,.]\s*count:\s*(\d+)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex CountPattern();

    // /paper chunkinfo (Paper 26.3): per world "Chunks in <world>:" followed by
    // "Total: N Inactive: N Full: N Block Ticking: N Entity Ticking: N", and a
    // summary "Chunks in all listed worlds:".
    [GeneratedRegex(@"Chunks in (.+?):\s*\n?\s*Total:\s*(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex ChunkSummaryPattern();

    // rcon-cli renders formatting codes as ANSI escape sequences.
    [GeneratedRegex(@"§.|\u001b\[[0-9;]*[A-Za-z]", RegexOptions.CultureInvariant)]
    private static partial Regex FormattingCodePattern();

    [GeneratedRegex("^[A-Za-z0-9_]{1,16}$", RegexOptions.CultureInvariant)]
    private static partial Regex PlayerNamePattern();

    [GeneratedRegex(@"There are (\d+) whitelisted players?(?:\(s\))?:?(.*)", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex WhitelistPattern();

    // Vanilla feedback of commands that changed nothing or failed.
    private static readonly string[] FailureFeedback =
    [
        "No player was found", "That player does not exist", "Player is already whitelisted",
        "Player is not whitelisted", "Whitelist is already turned", "Nothing changed",
        "Unknown or incomplete command", "Incorrect argument"
    ];

    private static readonly string[] SuccessFeedback =
    [
        "Kicked ", "Added ", "Removed ", "Made ", "Whitelist is now turned", "Reloaded the whitelist"
    ];

    public static bool IsValidPlayerName(string? name) => name is not null && PlayerNamePattern().IsMatch(name);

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

    // Loaded chunks of every world: the "all listed worlds" summary, otherwise
    // the sum of the per-world totals. Null when the output is not a chunk summary.
    public static int? ParseChunkInfo(string output)
    {
        var matches = ChunkSummaryPattern().Matches(Clean(output).Replace("\r", string.Empty, StringComparison.Ordinal));
        if (matches.Count == 0)
        {
            return null;
        }

        var totals = matches
            .Select(match => (World: match.Groups[1].Value.Trim(),
                Total: int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var total) ? total : (int?)null))
            .ToArray();
        if (totals.Any(item => item.Total is null))
        {
            return null;
        }

        return totals.FirstOrDefault(item => item.World == "all listed worlds") is { World: not null } summary &&
               totals.Any(item => item.World == "all listed worlds")
            ? summary.Total
            : totals.Sum(item => item.Total!.Value);
    }

    // Vanilla's answer to a command the server does not know.
    public static bool IsUnknownCommand(string output) =>
        Clean(output).Contains("Unknown or incomplete command", StringComparison.OrdinalIgnoreCase);

    private static double? Number(Match match) =>
        match.Success &&
        double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private static string Clean(string output) => FormattingCodePattern().Replace(output, string.Empty);

    public static IReadOnlyList<string>? ParseWhitelist(string output)
    {
        var text = Clean(output).Trim();
        if (text.StartsWith("There are no whitelisted players", StringComparison.Ordinal))
        {
            return [];
        }

        var match = WhitelistPattern().Match(text);
        return match.Success ? Names(match.Groups[2].Value) : null;
    }

    // ops.json: [{ "uuid": "...", "name": "Steve", "level": 4, ... }]
    public static IReadOnlyList<GameOperator>? ParseOperators(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            return document.RootElement.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.Object &&
                               item.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String &&
                               IsValidPlayerName(name.GetString()))
                .Select(item => new GameOperator(
                    item.GetProperty("name").GetString()!,
                    item.TryGetProperty("level", out var level) && level.TryGetInt32(out var value) ? value : null))
                .DistinctBy(item => item.Name, StringComparer.Ordinal)
                .Take(MaxPlayerNames)
                .ToArray();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static GameActionOutcome InterpretOutcome(string output)
    {
        var text = Clean(output).Trim();
        if (text.Length == 0)
        {
            return new GameActionOutcome(null, "The server accepted the command without feedback.");
        }

        if (FailureFeedback.Any(item => text.Contains(item, StringComparison.Ordinal)))
        {
            return new GameActionOutcome(false, text);
        }

        return new GameActionOutcome(
            SuccessFeedback.Any(item => text.StartsWith(item, StringComparison.Ordinal)) ? true : null, text);
    }

    private static string[] Names(string list) =>
        list
            .Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(name => PlayerNamePattern().IsMatch(name))
            .Distinct(StringComparer.Ordinal)
            .Take(MaxPlayerNames)
            .ToArray();
}
