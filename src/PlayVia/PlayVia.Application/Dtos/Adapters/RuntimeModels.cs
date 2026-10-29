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
    string? ActiveWorld,
    string? StagedWorldsDirectory,
    string FileOwner);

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
