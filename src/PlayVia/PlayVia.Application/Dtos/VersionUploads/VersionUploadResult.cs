using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.VersionUploads;

// A user-safe validation finding. Never put configuration values, secrets,
// absolute host paths or raw container output in an issue.
public sealed record UploadIssue(
    string Code,
    string Message,
    string? Path = null,
    string? Property = null,
    string? TokenId = null,
    int? Line = null,
    int? Column = null);

public sealed record VersionUploadResult(
    Guid OperationId,
    bool Succeeded,
    VersionUploadStage Stage,
    Guid? ServerDefinitionId,
    Guid? ServerDefinitionVersionId,
    int FileCount,
    long TotalBytes,
    string? ErrorCode,
    string? ErrorMessage,
    IReadOnlyList<UploadIssue> Issues);

public sealed record UploadOperationStart(
    Guid OwnerUserId,
    Guid? ServerDefinitionId,
    string RequestedVersion);

public sealed record UploadCompletion(
    Guid ServerDefinitionId,
    Guid ServerDefinitionVersionId);

public sealed record UploadFailure(
    VersionUploadStage Stage,
    string ErrorCode,
    string Message,
    IReadOnlyList<UploadIssue> Issues,
    bool Cancelled);

public sealed record VersionUploadStatusDto(
    Guid OperationId,
    VersionUploadStatus Status,
    VersionUploadStage Stage,
    string StageCode,
    string Message,
    string? ErrorCode,
    string? ErrorMessage,
    IReadOnlyList<UploadIssue> Issues,
    Guid? ServerDefinitionId,
    Guid? ServerDefinitionVersionId,
    DateTimeOffset StartedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt);

// Stable machine-readable stage codes and safe human-readable messages.
public static class VersionUploadStages
{
    public static string Code(VersionUploadStage stage) => stage switch
    {
        VersionUploadStage.Received => "upload_received",
        VersionUploadStage.ValidatingRequest => "validating_request",
        VersionUploadStage.ValidatingManifest => "validating_manifest",
        VersionUploadStage.InspectingArchive => "inspecting_archive",
        VersionUploadStage.ValidatingTokens => "validating_tokens",
        VersionUploadStage.ValidatingFeatures => "validating_features",
        VersionUploadStage.PreparingSmokeTest => "preparing_smoke_test",
        VersionUploadStage.StartingTestDeployment => "starting_test_deployment",
        VersionUploadStage.CheckingReadiness => "checking_readiness",
        VersionUploadStage.ProcessingArtifacts => "processing_artifacts",
        VersionUploadStage.SavingVersion => "saving_version",
        VersionUploadStage.Completed => "completed",
        VersionUploadStage.Failed => "failed",
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    public static string Message(VersionUploadStage stage) => stage switch
    {
        VersionUploadStage.Received => "Upload received.",
        VersionUploadStage.ValidatingRequest => "Validating the upload request.",
        VersionUploadStage.ValidatingManifest => "Validating the configuration manifest.",
        VersionUploadStage.InspectingArchive => "Inspecting the package archive.",
        VersionUploadStage.ValidatingTokens => "Validating PlayVia file tokens.",
        VersionUploadStage.ValidatingFeatures => "Verifying the adapter and declared features.",
        VersionUploadStage.PreparingSmokeTest => "Preparing the smoke test.",
        VersionUploadStage.StartingTestDeployment => "Starting the test deployment.",
        VersionUploadStage.CheckingReadiness => "Checking service readiness.",
        VersionUploadStage.ProcessingArtifacts => "Processing file artifacts.",
        VersionUploadStage.SavingVersion => "Saving the version.",
        VersionUploadStage.Completed => "Upload completed.",
        VersionUploadStage.Failed => "Upload failed.",
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };
}
