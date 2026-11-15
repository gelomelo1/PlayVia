using System.Globalization;

namespace PlayVia.Application.Services;

public sealed record ContainerFileEntry(string Directory, string Name, long? SizeBytes, DateTimeOffset? ModifiedAt);

// Fixed argument lists for file management inside a game service (run without
// a shell) and parsers of their output. Paths must come from an adapter's
// trusted layout plus names validated by ServerContentNamePolicy.
public static class ContainerFileCommands
{
    public const string FileFormat = "%h\t%f\t%s\t%T@\n";
    public const string WorldFormat = "%h\t%T@\n";
    public const string FolderFormat = "%p\t%T@\n";

    public static string[] MakeDirectories(params string[] paths) => ["mkdir", "-p", "--", .. paths];

    // -n never overwrites; -T never moves into an existing directory.
    public static string[] Move(string from, string to) => ["mv", "-n", "-T", "--", from, to];

    // Removes exactly one entry (a folder with its content when recursive).
    public static string[] Remove(string path, bool recursive) =>
        recursive ? ["rm", "-rf", "--", path] : ["rm", "-f", "--", path];

    public static string[] ChangeOwner(string owner, bool recursive, params string[] paths) =>
        recursive ? ["chown", "-R", "--", owner, .. paths] : ["chown", "--", owner, .. paths];

    // Regular files directly inside the directories; missing directories list nothing.
    public static string[] ListFiles(params string[] directories) =>
        ["find", .. directories, "-mindepth", "1", "-maxdepth", "1", "-type", "f", "-printf", FileFormat];

    // World folders directly inside the directories: those that contain the
    // game's marker file, or every folder when the game names none. Each line
    // is "<world folder>\t<modified>".
    public static string[] ListWorlds(string? markerFile, params string[] directories) =>
        markerFile is null
            ? ["find", .. directories, "-mindepth", "1", "-maxdepth", "1", "-type", "d", "-printf", FolderFormat]
            : ["find", .. directories, "-mindepth", "2", "-maxdepth", "2", "-type", "f", "-name", markerFile, "-printf", WorldFormat];

    // Entries directly inside a directory as "<type>\t<name>" (type d or f).
    public static string[] ListEntries(string directory) =>
        ["find", directory, "-mindepth", "1", "-maxdepth", "1", "-printf", "%y\t%f\n"];

    public static IReadOnlyList<(char Type, string Name)> ParseEntries(string output) =>
        Lines(output)
            .Select(line => line.Split('\t'))
            .Where(parts => parts.Length == 2 && parts[0].Length == 1)
            .Select(parts => (parts[0][0], parts[1]))
            .ToArray();

    public static string Combine(string directory, string name) => directory.TrimEnd('/') + "/" + name;

    public static IReadOnlyList<ContainerFileEntry> ParseFiles(string output) =>
        Lines(output)
            .Select(line => line.Split('\t'))
            .Where(parts => parts.Length == 4)
            .Select(parts => new ContainerFileEntry(
                parts[0],
                parts[1],
                long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var size) ? size : null,
                Timestamp(parts[3])))
            .ToArray();

    public static IReadOnlyList<ContainerFileEntry> ParseWorlds(string output) =>
        Lines(output)
            .Select(line => line.Split('\t'))
            .Where(parts => parts.Length == 2 && parts[0].LastIndexOf('/') > 0)
            .Select(parts => new ContainerFileEntry(
                parts[0][..parts[0].LastIndexOf('/')],
                parts[0][(parts[0].LastIndexOf('/') + 1)..],
                null,
                Timestamp(parts[1])))
            .ToArray();

    private static IEnumerable<string> Lines(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5000);

    private static DateTimeOffset? Timestamp(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds * 1000))
            : null;
}
