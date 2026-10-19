using System.Text.RegularExpressions;

namespace PlayVia.Domain.Validations;

public static class GameVersionTagPolicy
{
    private static readonly Regex NumericVersionPattern = new(
        @"^[vV]?(?<version>(?:0|[1-9]\d*)(?:\.(?:0|[1-9]\d*)){1,3}(?:-(?:alpha|beta|pre|rc|snapshot)(?:[.-]?[0-9A-Za-z]+)*)?(?:\+[0-9A-Za-z.-]+)?)$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SnapshotVersionPattern = new(
        @"^\d{2}w\d{2}[a-z]$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static IReadOnlyList<string> NormalizeTags(IEnumerable<string?>? tags)
    {
        if (tags is null)
        {
            return [];
        }

        var normalized = new List<string>();
        var uniqueTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in tags)
        {
            var value = tag?.Trim();
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            if (TryNormalizeGameVersion(value, out var gameVersion))
            {
                value = gameVersion;
            }

            if (uniqueTags.Add(value))
            {
                normalized.Add(value);
            }
        }

        return normalized;
    }

    public static IReadOnlyList<string> ExtractGameVersions(
        IEnumerable<string?>? tags)
    {
        return NormalizeTags(tags)
            .Where(tag => TryNormalizeGameVersion(tag, out _))
            .OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static IReadOnlyList<string> ExtractOtherTags(
        IEnumerable<string?>? tags) =>
        NormalizeTags(tags)
            .Where(tag => !TryNormalizeGameVersion(tag, out _))
            .ToArray();

    public static bool TryNormalizeGameVersion(
        string? tag,
        out string gameVersion)
    {
        gameVersion = string.Empty;
        var candidate = tag?.Trim();
        if (string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        var match = NumericVersionPattern.Match(candidate);
        if (match.Success)
        {
            gameVersion = match.Groups["version"].Value;
            return true;
        }

        if (!SnapshotVersionPattern.IsMatch(candidate))
        {
            return false;
        }

        gameVersion = candidate.ToLowerInvariant();
        return true;
    }
}
