using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Dtos.VersionUploads;

public sealed record ContainerDeploymentRequest(
    Guid OperationId,
    // "validation" for smoke tests; future instance operations use their own value.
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
    IReadOnlyDictionary<int, int> PublishedLoopbackPorts);

public sealed record ContainerDeploymentStatus(
    IReadOnlyList<ContainerServiceStatus> Services);

public enum ContainerFailureKind
{
    RuntimeUnavailable = 0,
    PolicyViolation = 1,
    StartFailed = 2,
    NotReady = 3,
    CleanupFailed = 4
}
