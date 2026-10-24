namespace PlayVia.Application.Dtos.VersionUploads;

public sealed record TokenOccurrence(
    string Identifier,
    int Offset,
    int Length,
    int Line,
    int Column,
    bool IsEscaped);

public sealed record MalformedToken(string Reason, int Offset, int Line, int Column);

public sealed record TokenScanResult(
    IReadOnlyList<TokenOccurrence> Occurrences,
    IReadOnlyList<MalformedToken> Malformed,
    bool IsText)
{
    public bool HasUnescapedTokens =>
        Occurrences.Any(item => !item.IsEscaped);

    public bool HasAnyToken =>
        Occurrences.Count > 0 || Malformed.Count > 0;
}

public sealed record PackageFile(string Path, long SizeBytes);

public sealed record PackageFileScan(string Path, TokenScanResult Scan);

public sealed record TokenResolution(
    ResolvedManifest? Manifest,
    IReadOnlyList<UploadIssue> Issues)
{
    public bool IsValid => Manifest is not null && Issues.Count == 0;
}

// Byte ranges of rendered output that were inserted values or unescaped
// literals; they are excluded from the unresolved-token check.
public sealed record RenderedFile(
    byte[] Content,
    IReadOnlyList<(int Start, int Length)> ProtectedRanges,
    IReadOnlyDictionary<string, int> ReplacementCounts);

public sealed record RenderResult(IReadOnlyList<UploadIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}

public sealed record ArchiveEntryInfo(
    string Path,
    long UncompressedBytes,
    long CompressedBytes);

public sealed record ArchiveInspection(
    IReadOnlyList<ArchiveEntryInfo> Files,
    long TotalUncompressedBytes,
    IReadOnlyList<UploadIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}

public sealed record ArchiveExtraction(
    IReadOnlyList<PackageFile> Files,
    IReadOnlyList<UploadIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}

public sealed record SmokeTestValues(
    IReadOnlyDictionary<string, string> TokenValues,
    IReadOnlyList<UploadIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}
