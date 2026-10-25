namespace PlayVia.Infrastructure.Storage;

// Local filesystem locations, bound from the "Storage" configuration section
// (environment: Storage__UploadSourceDirectory, Storage__ArtifactStorageDirectory,
// Storage__WorkspaceDirectory, Storage__ServerDirectory). All paths must be valid
// for the process that reads them. Incoming ZIPs, temporary workspaces, durable
// server workspaces and permanent blobs must live in separate, non-nested
// directories.
public sealed class LocalStorageOptions
{
    public const string SectionName = "Storage";
    public const string DefaultServerDirectoryName = "servers";

    public string? UploadSourceDirectory { get; set; }
    public string? ArtifactStorageDirectory { get; set; }
    public string? WorkspaceDirectory { get; set; }

    // Optional; defaults to a "servers" directory beside WorkspaceDirectory.
    public string? ServerDirectory { get; set; }

    public string ResolveServerDirectory()
    {
        if (!string.IsNullOrWhiteSpace(ServerDirectory))
        {
            return Resolve(ServerDirectory, nameof(ServerDirectory), create: true);
        }

        var workspaces = ResolveWorkspaceDirectory();
        var parent = Path.GetDirectoryName(workspaces)
            ?? throw new InvalidOperationException(
                $"{SectionName}:{nameof(ServerDirectory)} must be configured when {nameof(WorkspaceDirectory)} is a root directory.");
        return Resolve(Path.Combine(parent, DefaultServerDirectoryName), nameof(ServerDirectory), create: true);
    }

    public string ResolveArtifactStorageDirectory() =>
        Resolve(ArtifactStorageDirectory, nameof(ArtifactStorageDirectory), create: true);

    public string ResolveWorkspaceDirectory() =>
        Resolve(WorkspaceDirectory, nameof(WorkspaceDirectory), create: true);

    public string ResolveUploadSourceDirectory() =>
        Resolve(UploadSourceDirectory, nameof(UploadSourceDirectory), create: false);

    private string Resolve(string? configured, string name, bool create)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            throw new InvalidOperationException(
                $"{SectionName}:{name} is not configured. Set the {SectionName}__{name} environment variable " +
                "(see src/infrastructure/compose/.env.dev.example) to an absolute directory that exists in this process.");
        }

        if (!Path.IsPathFullyQualified(configured))
        {
            throw new InvalidOperationException(
                $"{SectionName}:{name} must be an absolute path.");
        }

        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(configured));
        EnsureSeparate(path, name);

        if (create)
        {
            try
            {
                Directory.CreateDirectory(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException(
                    $"{SectionName}:{name} ('{path}') cannot be created or accessed by this process.",
                    exception);
            }
        }
        else if (!Directory.Exists(path))
        {
            throw new InvalidOperationException(
                $"{SectionName}:{name} ('{path}') does not exist in this process.");
        }

        return path;
    }

    private void EnsureSeparate(string path, string name)
    {
        var others = new Dictionary<string, string?>
        {
            [nameof(UploadSourceDirectory)] = UploadSourceDirectory,
            [nameof(ArtifactStorageDirectory)] = ArtifactStorageDirectory,
            [nameof(WorkspaceDirectory)] = WorkspaceDirectory,
            [nameof(ServerDirectory)] = ServerDirectory
        };

        foreach (var (otherName, other) in others)
        {
            if (otherName == name || string.IsNullOrWhiteSpace(other) || !Path.IsPathFullyQualified(other))
            {
                continue;
            }

            var otherPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(other));
            if (IsSameOrNested(path, otherPath) || IsSameOrNested(otherPath, path))
            {
                throw new InvalidOperationException(
                    $"{SectionName}:{name} and {SectionName}:{otherName} must be separate, non-nested directories.");
            }
        }
    }

    private static bool IsSameOrNested(string path, string parent) =>
        path.Equals(parent, StringComparison.Ordinal) ||
        path.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.Ordinal);
}
