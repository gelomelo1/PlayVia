using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Dtos.VersionUploads;

public sealed record ContainerDeploymentRequest(
    Guid OperationId,
    // "validation" for smoke tests and "server" for server instances, whose
    // OperationId is the stable instance ID so the deployment name never changes.
    string Purpose,
    IWorkspaceDirectory Workspace,
    // The probed service and the container ports that must be reachable from
    // the PlayVia process (TCP/HTTP probes).
    string? ProbeService,
    IReadOnlyCollection<int> ProbePorts);

// Opaque handle for a started deployment.
public sealed record ContainerDeployment(string ProjectName);

public enum ContainerHealth
{
    None = 0,
    Starting = 1,
    Healthy = 2,
    Unhealthy = 3
}

public sealed record ContainerServiceStatus(
    string Service,
    string State,
    ContainerHealth Health,
    IReadOnlyDictionary<int, int> PublishedLoopbackPorts,
    // The main process's exit code of an exited container (137: killed).
    int? ExitCode = null);

public sealed record ContainerDeploymentStatus(
    IReadOnlyList<ContainerServiceStatus> Services,
    // Host at which PublishedLoopbackPorts are reachable from the PlayVia process.
    string EndpointHost = "127.0.0.1");

// Exit code and bounded output of a command run inside a container. Output is
// untrusted; never show it to users without sanitizing it. ErrorOutput is a
// bounded tail of standard error for classification and server logs only.
public sealed record ContainerCommandResult(int ExitCode, string Output, bool TimedOut, string ErrorOutput = "");

// A named volume mounted into a service's container: the volume's name and
// the absolute path it is mounted at inside the container (never a host path).
public sealed record ContainerVolumeMount(string Volume, string Path);

// Runtime-reported resource usage; values the runtime cannot provide are null.
public sealed record ContainerResourceUsage(
    double? CpuPercent,
    long? MemoryUsageBytes,
    long? MemoryLimitBytes);

public enum ContainerFailureKind
{
    RuntimeUnavailable = 0,
    PolicyViolation = 1,
    StartFailed = 2,
    NotReady = 3,
    CleanupFailed = 4,
    // The service's main process ended while PlayVia waited for it to become
    // ready (for example a game that refused to load); waiting longer cannot help.
    Exited = 5
}
