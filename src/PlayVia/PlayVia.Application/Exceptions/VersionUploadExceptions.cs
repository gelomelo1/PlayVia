using PlayVia.Application.Dtos.VersionUploads;

namespace PlayVia.Application.Exceptions;

// An expected, user-safe upload failure. Message and issues must not contain
// secrets, configuration values, absolute paths or raw container output.
public sealed class VersionUploadException(
    string errorCode,
    string message,
    IReadOnlyList<UploadIssue>? issues = null,
    Exception? innerException = null)
    : Exception(message, innerException)
{
    public string ErrorCode { get; } = errorCode;
    public IReadOnlyList<UploadIssue> Issues { get; } = issues ?? [];
}

public sealed class ContainerRuntimeException(
    ContainerFailureKind kind,
    string message,
    IReadOnlyList<UploadIssue>? issues = null,
    Exception? innerException = null)
    : Exception(message, innerException)
{
    public ContainerFailureKind Kind { get; } = kind;
    public IReadOnlyList<UploadIssue> Issues { get; } = issues ?? [];
}
