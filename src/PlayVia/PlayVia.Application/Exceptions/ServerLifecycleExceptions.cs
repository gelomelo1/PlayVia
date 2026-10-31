using PlayVia.Application.Dtos.Servers;

namespace PlayVia.Application.Exceptions;

public enum ServerRequestFailureKind
{
    Validation = 0,
    NotFound = 1,
    Conflict = 2,
    Unavailable = 3
}

// An expected, user-safe rejection of a server, draft or operation request.
// Another user's resources are reported exactly like missing ones.
public sealed class ServerRequestException(
    ServerRequestFailureKind kind,
    string errorCode,
    string message,
    IReadOnlyList<ServerIssue>? issues = null,
    Exception? innerException = null)
    : Exception(message, innerException)
{
    public ServerRequestFailureKind Kind { get; } = kind;
    public string ErrorCode { get; } = errorCode;
    public IReadOnlyList<ServerIssue> Issues { get; } = issues ?? [];

    public static ServerRequestException NotFound(string what) =>
        new(ServerRequestFailureKind.NotFound, $"{what.ToLowerInvariant()}_not_found", $"The {what.ToLowerInvariant()} was not found.");
}

public enum DeploymentFailureKind
{
    // The hosting mode or capability is not implemented.
    Unsupported = 0,
    RuntimeUnavailable = 1,
    InvalidConfiguration = 2,
    MissingArtifacts = 3,
    PolicyViolation = 4,
    CreateFailed = 5,
    StartFailed = 6,
    NotReady = 7,
    StopFailed = 8,
    RemoveFailed = 9,
    Timeout = 10,
    // A file or console operation inside the server's runtime failed.
    CommandFailed = 11,
    // Recreation did not reattach the server's existing persistent storage.
    StorageMismatch = 12,
    // The server's main process ended while it was starting.
    Exited = 13
}

// A classified failure of a deployment strategy. Message is a safe summary;
// raw runtime output belongs only in the inner exception and server logs.
public sealed class DeploymentException(
    DeploymentFailureKind kind,
    string message,
    IReadOnlyList<ServerIssue>? issues = null,
    Exception? innerException = null)
    : Exception(message, innerException)
{
    public DeploymentFailureKind Kind { get; } = kind;
    public IReadOnlyList<ServerIssue> Issues { get; } = issues ?? [];
}
