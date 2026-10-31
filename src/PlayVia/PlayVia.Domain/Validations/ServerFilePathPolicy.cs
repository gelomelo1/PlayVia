namespace PlayVia.Domain.Validations;

// Paths of the server file manager. A path is relative to one storage root
// and is validated before anything reaches the container: no absolute paths,
// no empty, "." or ".." segments, no backslashes, NUL or other control
// characters, and bounded segment length, depth and total length. The
// container additionally confines every resolved path to the root.
public static class ServerFilePathPolicy
{
    public const int MaxNameLength = 255;
    public const int MaxDepth = 32;
    public const int MaxPathLength = 1024;

    // A single file or directory name.
    public static bool IsValidName(string? name) =>
        name is { Length: > 0 and <= MaxNameLength } &&
        name is not "." and not ".." &&
        name.Trim().Length > 0 &&
        !name.Any(character => character is '/' or '\\' || char.IsControl(character) ||
                               char.GetUnicodeCategory(character) is System.Globalization.UnicodeCategory.Format
                                   or System.Globalization.UnicodeCategory.LineSeparator
                                   or System.Globalization.UnicodeCategory.ParagraphSeparator);

    // Normalizes a root-relative path ("" is the root itself). Returns false
    // for anything that is not a plain sequence of valid names.
    public static bool TryNormalize(string? path, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrEmpty(path) || path == "/")
        {
            return true;
        }

        if (path.Length > MaxPathLength || path.StartsWith('/') || path.EndsWith('/'))
        {
            return false;
        }

        var segments = path.Split('/');
        if (segments.Length > MaxDepth || !segments.All(IsValidName))
        {
            return false;
        }

        normalized = path;
        return true;
    }

    // The parent of a normalized, non-root path, and its last segment.
    public static (string Parent, string Name) Split(string normalized)
    {
        var index = normalized.LastIndexOf('/');
        return index < 0 ? (string.Empty, normalized) : (normalized[..index], normalized[(index + 1)..]);
    }

    public static string Combine(string directory, string name) =>
        directory.Length == 0 ? name : directory + "/" + name;
}
