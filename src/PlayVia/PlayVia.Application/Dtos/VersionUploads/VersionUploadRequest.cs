using System.Text.Json;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.VersionUploads;

// Everything the upload pipeline needs from its caller.
//
// Stream ownership: the caller opens, owns and disposes Archive. The pipeline
// only reads it (rewinding to the start before each pass) and never disposes it.
// The stream must be readable and seekable.
public sealed record VersionUploadRequest
{
    public required Guid OwnerUserId { get; init; }

    // Exactly one of ServerDefinitionId and NewServerDefinition is required.
    public Guid? ServerDefinitionId { get; init; }
    public NewServerDefinitionData? NewServerDefinition { get; init; }

    public required string Version { get; init; }
    public string ChangeNotes { get; init; } = string.Empty;
    public IReadOnlyList<string> Tags { get; init; } = [];

    // True publishes the version once every pipeline stage has succeeded.
    public bool PublishOnSuccess { get; init; }

    public required string UserManifestJson { get; init; }

    // Optional monitoring adapter selection (see IGameMonitorRegistry). It is
    // validated with the request and frozen with the version.
    public string? MonitoringConfigurationJson { get; init; }

    // Optional adapter selection, runtime metadata and declared features (see
    // AdapterConfigurationValidator). Declared features must pass verification.
    public string? AdapterConfigurationJson { get; init; }

    public required Stream Archive { get; init; }
    public required SmokeTestConfiguration SmokeTest { get; init; }
}

public sealed record NewServerDefinitionData(
    Guid GameId,
    string Name,
    string Slug,
    string Description,
    PublisherType PublisherType,
    ServerDefinitionVisibility Visibility);

// Test-only configuration. Values are keyed by manifest field ID; fields that
// are omitted use their manifest default. Values are never persisted.
public sealed record SmokeTestConfiguration(
    IReadOnlyDictionary<string, JsonElement> Values,
    ReadinessProbe Probe);

public enum ReadinessProbeKind
{
    // The service's declared (Compose or image) health check reports healthy.
    ComposeHealthCheck = 0,
    // A TCP connection to a published container port succeeds.
    Tcp = 1,
    // An HTTP GET to a published container port returns the expected status.
    Http = 2
}

public sealed record ReadinessProbe(
    ReadinessProbeKind Kind,
    string Service,
    int? ContainerPort = null,
    string HttpPath = "/",
    int ExpectedHttpStatus = 200,
    TimeSpan? Timeout = null);
