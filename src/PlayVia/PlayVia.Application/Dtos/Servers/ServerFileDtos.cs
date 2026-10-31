namespace PlayVia.Application.Dtos.Servers;

// The file manager of a server's persistent storage. Paths are always
// relative to one storage root (a named volume of the server's main
// container); clients never send absolute, host or container paths.

public enum ServerFileType
{
    File = 0,
    Directory = 1,
    SymbolicLink = 2,
    // A device, socket or pipe; listed but never opened.
    Other = 3
}

/// <summary>One storage root: a persistent volume and where the game sees it inside its container.</summary>
public sealed record ServerFileRootDto(
    // Stable identifier to send back (the volume's name in the server's package).
    string Id,
    // The mount path inside the container, for orientation (never a host path).
    string ContainerPath);

public sealed record ServerFileEntryDto(
    string Name,
    // Root-relative path of the entry.
    string Path,
    ServerFileType Type,
    // For symbolic links: whether the link leads to a directory inside the storage.
    bool IsDirectoryLink,
    long? SizeBytes,
    DateTimeOffset? ModifiedAt,
    // Protected files (credentials) cannot be opened, changed or deleted.
    bool Protected);

public sealed record ServerFileLimitsDto(
    long MaxUploadBytes,
    long MaxDownloadBytes,
    long MaxTextBytes,
    int MaxEntries);

/// <summary>A directory listing of the server's persistent storage.</summary>
public sealed record ServerFilesDto(
    // A platform capability of the hosting runtime; works while the server is stopped.
    RuntimeCapabilityDto Capability,
    IReadOnlyList<ServerFileRootDto> Roots,
    // The listed root and root-relative directory ("" is the root).
    string? Root,
    string Path,
    IReadOnlyList<ServerFileEntryDto> Entries,
    // More entries exist than were returned.
    bool Truncated,
    bool ServerRunning,
    // Changes are rejected while a lifecycle operation is in progress.
    bool ChangesBlocked,
    string? ChangesBlockedReason,
    ServerFileLimitsDto Limits);

/// <summary>A text file's content for viewing and editing.</summary>
public sealed record ServerTextFileDto(
    string Root,
    string Path,
    string Content,
    // Opaque version of the stored content; send it back when saving.
    string Version,
    long SizeBytes,
    // Credential values were replaced by a placeholder; saving keeps the stored values.
    bool Redacted,
    string? Notice);

public sealed record SaveServerTextFileRequest(
    string Root,
    string Path,
    string Content,
    // The version that was edited; null creates a new file that must not exist yet.
    string? ExpectedVersion);

public sealed record ServerFilePathRequest(string Root, string Path);

/// <summary>Renames or moves an entry within one root; the destination must not exist.</summary>
public sealed record MoveServerFileRequest(string Root, string From, string To);

public sealed record ServerFileChangeResultDto(
    string Root,
    string Path,
    string Message,
    long? SizeBytes = null);

// A file download: its name and content, streamed from the container.
public sealed record ServerFileDownload(string FileName, Stream Content) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

// Bound from the "ServerFiles" configuration section.
public sealed class ServerFileOptions
{
    public const string SectionName = "ServerFiles";

    // File operations run inside the container as this (non-root by default)
    // user, the same as the container command line, so the file manager can
    // never do more than the terminal could.
    public string? User { get; set; } = "1000:1000";

    public long MaxUploadBytes { get; set; } = 256L * 1024 * 1024;
    // The browser holds a download in memory before saving it.
    public long MaxDownloadBytes { get; set; } = 512L * 1024 * 1024;
    public long MaxTextBytes { get; set; } = 1024 * 1024;
    public int MaxEntries { get; set; } = 2000;
    public TimeSpan CommandTimeout { get; set; } = TimeSpan.FromSeconds(60);
    public TimeSpan UploadTimeout { get; set; } = TimeSpan.FromMinutes(15);

    // The upload request limit enforced before the service sees a request.
    public const long MaxUploadRequestBytes = 2L * 1024 * 1024 * 1024;

    public void Validate()
    {
        if (MaxUploadBytes <= 0 || MaxUploadBytes > MaxUploadRequestBytes || MaxDownloadBytes <= 0 ||
            MaxTextBytes is < 1024 or > 16 * 1024 * 1024 || MaxEntries is < 10 or > 50_000 ||
            CommandTimeout <= TimeSpan.Zero || UploadTimeout <= TimeSpan.Zero)
        {
            throw new InvalidOperationException("ServerFiles configuration is invalid.");
        }
    }
}
