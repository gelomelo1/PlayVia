using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Servers;

// Internal contracts between the lifecycle pipeline and deployment strategies.
// None of these are API responses: they may carry runtime handles.

// A pinned package file of a version and the location of its immutable content.
public sealed record ServerPackageFile(
    string Path,
    string Sha256,
    long SizeBytes,
    string StorageKey);

// The criterion that confirms Running: Service's declared container health
// check when it has one, otherwise a TCP connection to Port of Service, and
// without a service, every container running and none unhealthy.
public sealed record ServerReadiness(string? Service, int? Port)
{
    public static ServerReadiness From(MonitoringConfiguration? configuration) =>
        configuration?.Game is { } game
            ? new ServerReadiness(game.Service, game.Port)
            : new ServerReadiness(null, null);
}

// Everything needed to provision one instance from its pinned version.
public sealed record ServerDeploymentContext(
    Guid ServerInstanceId,
    Guid OperationId,
    HostingMode HostingMode,
    ResolvedManifest ResolvedManifest,
    IReadOnlyList<ServerPackageFile> Files,
    // Rendered token values keyed by token identifier. Never log them.
    IReadOnlyDictionary<string, string> TokenValues,
    ServerReadiness Readiness);

// Identifies an instance's runtime for operations after provisioning.
public sealed record ServerRuntimeReference(
    Guid ServerInstanceId,
    HostingMode HostingMode,
    string? RuntimeId,
    ServerReadiness Readiness);

// Result of provisioning: the opaque handle persisted on the instance.
public sealed record ServerDeploymentHandle(
    string RuntimeId,
    string RuntimeMetadataJson);

public sealed record ServerEndpoint(int ContainerPort, string Host, int Port);

public sealed record ServerServiceObservation(
    string Service,
    string State,
    ContainerHealth Health,
    IReadOnlyList<ServerEndpoint> Endpoints,
    int? ExitCode = null)
{
    // SIGKILL: the runtime killed the process, for example when a graceful
    // stop did not finish within its grace period.
    public const int KilledExitCode = 137;

    public bool IsRunning => State == "running";
}

// A point-in-time observation of an instance's runtime.
public sealed record ServerRuntimeObservation(
    bool Exists,
    IReadOnlyList<ServerServiceObservation> Services,
    ContainerResourceUsage? Usage,
    DateTimeOffset ObservedAt)
{
    public bool AnyRunning => Services.Any(service => service.IsRunning);
}
