using System.Text;

namespace PlayVia.Domain.Validations;

// Rules for the logical, package-relative file paths of a definition version.
public static class PackagePathPolicy
{
    public const int MaxPathLength = 400;
    public const int MaxSegmentLength = 255;

    public static bool IsNormalizedRelativePath(string path) =>
        TryNormalize(path, out var normalized) &&
        string.Equals(normalized, path, StringComparison.Ordinal);

    // Accepts '/' or '\' separators and returns the canonical form: NFC,
    // '/' separators, no empty, '.' or '..' segments, no drive or root.
    public static bool TryNormalize(string? path, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrEmpty(path) || path.Length > MaxPathLength * 2)
        {
            return false;
        }

        if (path.Any(character =>
                char.IsControl(character) || character == ':' || character == '\0'))
        {
            return false;
        }

        string composed;
        try
        {
            composed = path.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return false;
        }

        var unified = composed.Replace('\\', '/');
        if (unified.StartsWith('/'))
        {
            return false;
        }

        var segments = unified.Split('/');
        foreach (var segment in segments)
        {
            if (segment.Length == 0 ||
                segment.Length > MaxSegmentLength ||
                segment is "." or ".." ||
                segment.EndsWith(' ') ||
                segment.EndsWith('.'))
            {
                return false;
            }
        }

        normalized = string.Join('/', segments);
        return normalized.Length <= MaxPathLength;
    }

    // Key used to detect names that collide on case-insensitive or
    // normalization-insensitive filesystems.
    public static string CollisionKey(string normalizedPath) =>
        normalizedPath.Normalize(NormalizationForm.FormKC).ToUpperInvariant();
}
