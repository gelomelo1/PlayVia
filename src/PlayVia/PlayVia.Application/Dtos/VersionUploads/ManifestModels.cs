using System.Text.Json;

namespace PlayVia.Application.Dtos.VersionUploads;

// Parsed form of UserManifestJson.
public sealed record UserManifest(
    int SchemaVersion,
    IReadOnlyList<ManifestField> Fields);

public sealed record ManifestField(
    string Id,
    string Label,
    string Type,
    JsonElement Default,
    string Section,
    string? Placeholder,
    IReadOnlyList<ManifestOption>? Options,
    double? Min,
    double? Max,
    double? Step,
    string? Hint,
    string? Regex,
    string? RegexErrorMessage,
    string? MinErrorMessage,
    string? MaxErrorMessage,
    bool Required,
    string? RequiredErrorMessage);

public sealed record ManifestOption(string Label, JsonElement Value);

public sealed record ManifestParseResult(
    UserManifest? Manifest,
    IReadOnlyList<UploadIssue> Issues)
{
    public bool IsValid => Manifest is not null && Issues.Count == 0;
}

// ResolvedManifestJson: validated template locations only. It never contains
// smoke-test values, secrets, absolute paths or hashes.
public sealed record ResolvedManifest(
    int SchemaVersion,
    string ComposeFile,
    string TokenSyntax,
    string EscapeSyntax,
    IReadOnlyList<ResolvedManifestField> Fields,
    IReadOnlyList<string> TemplateFiles);

public sealed record ResolvedManifestField(
    string Id,
    string FieldType,
    IReadOnlyList<ResolvedManifestFile> Files);

public sealed record ResolvedManifestFile(
    string Path,
    IReadOnlyList<ResolvedManifestOccurrence> Occurrences);

public sealed record ResolvedManifestOccurrence(int Line, int Column);

// Wording and property paths of configuration-value issues, so the same field
// rules serve smoke tests and real server configurations.
public sealed record ConfigurationValueContext(
    string Subject,
    string ValueSubject,
    string PropertyPrefix)
{
    public static readonly ConfigurationValueContext SmokeTest =
        new("smoke-test configuration", "smoke-test value", "smokeTest.values");

    public static readonly ConfigurationValueContext Server =
        new("server configuration", "value", "configuration");
}
