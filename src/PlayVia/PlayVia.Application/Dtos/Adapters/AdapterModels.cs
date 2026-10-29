using System.Text.Json;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Adapters;

// Seed definition of one registered adapter and its features. AdapterCatalog
// is the single source for the reference rows; the database is the registry.
public sealed record AdapterCatalogEntry(
    Guid Id,
    string Key,
    string Name,
    string Description,
    RegistryStatus Status,
    string Applicability,
    IReadOnlyList<string> SupportedGames,
    IReadOnlyList<FeatureCatalogEntry> Features);

public sealed record FeatureCatalogEntry(
    Guid Id,
    string Key,
    string Name,
    string Description,
    FeatureCategory Category,
    FeatureKind Kind,
    int DisplayOrder,
    RegistryStatus Status,
    string Requirements,
    string Unit = "");

// Registry rows as read from the database.
public sealed record RegisteredAdapter(
    Guid Id,
    string Key,
    string Name,
    RegistryStatus Status,
    IReadOnlyList<string> SupportedGames,
    IReadOnlyList<RegisteredFeature> Features);

public sealed record RegisteredFeature(
    Guid Id,
    string Key,
    string Name,
    string Description,
    FeatureCategory Category,
    FeatureKind Kind,
    int DisplayOrder,
    RegistryStatus Status,
    string Requirements,
    string Unit);

// Author-supplied ServerDefinitionVersion adapter configuration, e.g.
// { "adapter": "minecraft", "service": "minecraft",
//   "runtime": { "distribution": "vanilla", "gameVersion": "latest" },
//   "features": ["player-count", "tps"] }
public sealed record AdapterConfiguration(
    string Adapter,
    string Service,
    JsonElement Runtime,
    IReadOnlyList<string> Features);

// A Compose service as declared in the package source (before tokens are rendered).
public sealed record ComposeServiceInfo(
    string Name,
    string? Image,
    IReadOnlyDictionary<string, string> Environment);

public sealed record ComposeReadResult(
    IReadOnlyDictionary<string, ComposeServiceInfo> Services,
    IReadOnlyList<UploadIssue> Issues);

public sealed record AdapterValidationContext(
    AdapterConfiguration Configuration,
    ComposeServiceInfo Service,
    MonitoringConfiguration? Monitoring);

public sealed record FeatureEvaluation(
    string Key,
    FeatureVerification Verification,
    string Reason);

// Adapter verdict: the normalized configuration persisted with the version
// and one evaluation per declared feature.
public sealed record AdapterValidationResult(
    string? NormalizedConfigurationJson,
    IReadOnlyList<FeatureEvaluation> Features,
    IReadOnlyList<UploadIssue> Issues);

// Validated adapter selection of an upload, saved with the version.
public sealed record VerifiedAdapterConfiguration(
    Guid AdapterId,
    string NormalizedConfigurationJson,
    IReadOnlyList<VerifiedFeature> Features);

public sealed record VerifiedFeature(Guid FeatureId, string Key, FeatureVerification Verification, string Reason);
