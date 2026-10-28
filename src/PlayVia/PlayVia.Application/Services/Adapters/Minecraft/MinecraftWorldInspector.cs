using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.VersionUploads;

namespace PlayVia.Application.Services.Adapters.Minecraft;

// Validates the folder structure of an uploaded world: exactly one level.dat,
// either at the archive root or inside one top-level folder, with every other
// file below that world folder. Executables and scripts are rejected.
public static class MinecraftWorldInspector
{
    private const string LevelFile = "level.dat";

    private static readonly string[] ForbiddenExtensions =
        [".jar", ".sh", ".bat", ".cmd", ".exe", ".dll", ".so", ".ps1", ".py", ".class"];

    public static ContentValidationResult Validate(IReadOnlyList<PackageFile> files)
    {
        var issues = new List<UploadIssue>();
        var levels = files.Where(file => file.Path == LevelFile || file.Path.EndsWith("/" + LevelFile, StringComparison.Ordinal)).ToArray();
        if (levels.Length != 1)
        {
            issues.Add(new UploadIssue(
                "world_structure_invalid",
                levels.Length == 0
                    ? "The archive does not contain a Minecraft world: level.dat is missing."
                    : "The archive contains more than one world (several level.dat files). Upload one world at a time."));
            return new ContentValidationResult([], issues, []);
        }

        var level = levels[0].Path;
        var depth = level.Count(character => character == '/');
        if (depth > 1)
        {
            issues.Add(new UploadIssue(
                "world_structure_invalid",
                "level.dat must be at the archive root or directly inside one top-level folder.",
                Path: level));
            return new ContentValidationResult([], issues, []);
        }

        var prefix = depth == 0 ? string.Empty : level[..(level.IndexOf('/') + 1)];
        var accepted = new List<ContentUploadFile>();
        foreach (var file in files)
        {
            if (!file.Path.StartsWith(prefix, StringComparison.Ordinal))
            {
                issues.Add(new UploadIssue("world_unexpected_file", "Every file must be inside the world folder.", Path: file.Path));
                continue;
            }

            if (ForbiddenExtensions.Any(extension => file.Path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
            {
                issues.Add(new UploadIssue("world_forbidden_file", "Worlds may not contain executables, scripts or Java archives.", Path: file.Path));
                continue;
            }

            var relative = file.Path[prefix.Length..];
            // A lock file from another server would block the world from loading.
            if (relative == "session.lock")
            {
                continue;
            }

            accepted.Add(new ContentUploadFile(file.Path, relative, file.SizeBytes));
        }

        return new ContentValidationResult(issues.Count == 0 ? accepted : [], issues, []);
    }
}
