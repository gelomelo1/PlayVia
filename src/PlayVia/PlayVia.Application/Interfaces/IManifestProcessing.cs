using System.Text.Json;
using PlayVia.Application.Dtos.VersionUploads;

namespace PlayVia.Application.Interfaces;

public interface IUserManifestParser
{
    ManifestParseResult Parse(string userManifestJson);
}

public interface IPlayViaTokenScanner
{
    // Plain-text, byte-aware scan. Never evaluates or expands anything.
    TokenScanResult Scan(ReadOnlySpan<byte> content);
}

public interface IPlayViaTokenRenderer
{
    // Literal, deterministic, non-recursive substitution of unescaped tokens by
    // their value (keyed by token identifier) and removal of the escape character.
    RenderedFile Render(
        ReadOnlySpan<byte> content,
        TokenScanResult scan,
        IReadOnlyDictionary<string, string> tokenValues);
}

public interface IPackageTokenResolver
{
    // Compares token occurrences with the field IDs and, when
    // valid, builds the resolved manifest from the actual package contents.
    TokenResolution Resolve(
        UserManifest manifest,
        IReadOnlyList<PackageFile> files,
        IReadOnlyList<PackageFileScan> scans);
}

public interface IManifestValueResolver
{
    // Validates supplied values with the field rules a real user configuration
    // would face and maps them to token values keyed by token identifier.
    SmokeTestValues Resolve(
        UserManifest manifest,
        IReadOnlyDictionary<string, JsonElement> suppliedValues);

    SmokeTestValues Resolve(
        UserManifest manifest,
        IReadOnlyDictionary<string, JsonElement> suppliedValues,
        ConfigurationValueContext context);
}

public interface IPackageRenderer
{
    // Writes a test-only rendered copy of the package into target and verifies
    // that no unresolved, unescaped token remains. The source is never modified.
    Task<RenderResult> RenderAsync(
        IWorkspaceDirectory source,
        IWorkspaceDirectory target,
        IReadOnlyList<PackageFile> files,
        IReadOnlyList<PackageFileScan> scans,
        ResolvedManifest resolved,
        IReadOnlyDictionary<string, string> tokenValues,
        CancellationToken cancellationToken);
}
