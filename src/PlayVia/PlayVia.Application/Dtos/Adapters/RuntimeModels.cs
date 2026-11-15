using PlayVia.Application.Dtos.VersionUploads;

namespace PlayVia.Application.Dtos.Adapters;

public enum MetricState
{
    Available = 0,
    // The server is not running, so nothing was read.
    NotRunning = 1,
    // The version, adapter or hosting mode cannot provide this metric.
    Unsupported = 2,
    // Supported, but the value could not be read right now.
    Unavailable = 3
}

public sealed record MetricReading(
    string Key,
    MetricState State,
    double? Value,
    string? Message,
    DateTimeOffset? ObservedAt);

public sealed record PlayerListReading(
    MetricState State,
    int? OnlinePlayers,
    int? MaxPlayers,
    IReadOnlyList<string> Names,
    string? Message);

public sealed record ConsoleCommandPlan(
    IReadOnlyList<string>? Arguments,
    string? RejectionCode,
    string? RejectionMessage)
{
    public bool IsAllowed => Arguments is not null;
}

public enum WhitelistAction
{
    Add = 0,
    Remove = 1,
    Enable = 2,
    Disable = 3
}

public enum OperatorAction
{
    Grant = 0,
    Revoke = 1
}

public sealed record GameOperator(string Name, int? Level);

public sealed record GameActionOutcome(bool? Succeeded, string Message);

// Directories inside the game service, resolved by the adapter. Absolute
// container paths; never host paths.
public sealed record ContentLayout(
    string Service,
    string DataDirectory,
    string? ModsDirectory,
    string? StagedModsDirectory,
    // The active world's folder name when WorldNameFile is null, otherwise
    // the name used while the file does not set one yet.
    string? ActiveWorld,
    string? StagedWorldsDirectory,
    string FileOwner,
    // The configuration file that names the active world folder, when the
    // game reads the name from a file the package leaves to the server: then
    // every world keeps its own folder name and switching worlds changes that
    // entry. Null when the folder name is fixed (always ActiveWorld).
    ServerSettingsFile? WorldNameFile = null,
    // The extension every mod file has (for example ".pak"); null when the
    // game accepts any safe file name.
    string? ModFileExtension = null,
    // A file every world folder contains, which identifies the folders that
    // are worlds; null when every folder in a worlds directory is a world.
    string? WorldMarkerFile = null,
    // What an upload must contain, in the game's terms, shown next to the
    // upload controls.
    string? ModUploadHint = null,
    string? WorldUploadHint = null);

// Player names and messages a game accepts (see IGameAdministrationAdapter).
public sealed record AdministrationRules(int MaxPlayerNameLength, int MaxMessageLength, string PlayerNameHint);

// A configuration file in a game service's storage that PlayVia changes in
// place, as the game's user.
public sealed record ServerSettingsFile(
    string Service,
    // Absolute container folder and file name of the configuration file.
    string Directory,
    string FileName,
    // The owner the file is written as (the game's user).
    string FileUser);

public sealed record ContentItem(
    string Name,
    long? SizeBytes,
    DateTimeOffset? ModifiedAt,
    string? Details);

// Result of validating uploaded content. Files are package-relative paths in
// the extracted upload and the names they get in the server's staging folder.
public sealed record ContentValidationResult(
    IReadOnlyList<ContentUploadFile> Files,
    IReadOnlyList<UploadIssue> Issues,
    IReadOnlyList<string> Notes)
{
    public bool IsValid => Issues.Count == 0 && Files.Count > 0;
}

public sealed record ContentUploadFile(
    string SourcePath,
    string TargetName,
    long SizeBytes,
    string? Description = null);

public enum ProtectedFileAccess
{
    // Never listed as accessible: not opened, downloaded, changed or deleted.
    Hidden = 0,
    // Shown and downloaded with the listed keys' values replaced by
    // ProtectedServerFile.RedactedValue (the game's file adapter knows the
    // file's format); saving keeps the stored values.
    Redacted = 1
}

// A file in the server's persistent storage that holds credentials, as an
// absolute path inside the game service's container.
public sealed record ProtectedServerFile(
    string ContainerPath,
    ProtectedFileAccess Access,
    IReadOnlyList<string> RedactedKeys,
    string Reason)
{
    // What a redacted value is shown as.
    public const string RedactedValue = "********";
}

// Where a game stores its message of the day and how a change takes effect.
// The file is changed in place: only the MOTD entry is rewritten.
public sealed record MotdSetting(
    string Service,
    // Absolute container folder and file name of the configuration file.
    string Directory,
    string FileName,
    // The owner the file is written as (the game's user).
    string FileUser,
    // True when the running game only reads the value at startup.
    bool AppliesAfterRestart,
    int MaxLength,
    int MaxLines,
    // How the game reads the value and how PlayVia changes it.
    string ApplyBehavior,
    // What may be entered (for example the game's formatting codes).
    string InputHelp)
{
    public ServerSettingsFile File => new(Service, Directory, FileName, FileUser);
}

// A validated and normalized MOTD, or a rejection.
public sealed record MotdValidation(string? Motd, string? RejectionCode, string? RejectionMessage)
{
    public bool IsValid => Motd is not null;
}
