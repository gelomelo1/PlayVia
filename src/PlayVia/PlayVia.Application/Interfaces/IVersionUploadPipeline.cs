using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Interfaces;

public interface IVersionUploadPipeline
{
    // Runs the full upload pipeline. Expected failures are returned as an
    // unsuccessful result with safe issues; cancellation is rethrown after
    // cleanup. The request's archive stream remains owned by the caller.
    Task<VersionUploadResult> UploadAsync(
        VersionUploadRequest request,
        CancellationToken cancellationToken);
}

// Write side of upload progress; replaceable with notifications later.
public interface IUploadProgressReporter
{
    Task<Guid> BeginAsync(UploadOperationStart start, CancellationToken cancellationToken);

    Task ReportStageAsync(
        Guid operationId,
        VersionUploadStage stage,
        CancellationToken cancellationToken);

    Task ReportCompletedAsync(
        Guid operationId,
        UploadCompletion completion,
        CancellationToken cancellationToken);

    Task ReportFailedAsync(
        Guid operationId,
        UploadFailure failure,
        CancellationToken cancellationToken);
}

// Read side for a future user-facing upload status endpoint.
public interface IVersionUploadStatusReader
{
    Task<VersionUploadStatusDto?> GetAsync(
        Guid operationId,
        Guid requestingUserId,
        CancellationToken cancellationToken);
}
