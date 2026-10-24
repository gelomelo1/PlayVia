using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Services;

// Persists upload status as VersionUploadOperation rows. Every call uses its own
// scope and DbContext, so a failed or cleared pipeline transaction can never
// roll back, or accidentally save, status updates.
public sealed class DatabaseUploadProgressReporter(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider) : IUploadProgressReporter, IVersionUploadStatusReader
{
    private const int MaxIssues = 50;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Guid> BeginAsync(
        UploadOperationStart start,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();

        var operation = new VersionUploadOperation
        {
            OwnerUserId = start.OwnerUserId,
            CreatedByUserId = start.OwnerUserId,
            ServerDefinitionId = start.ServerDefinitionId,
            RequestedVersion = Truncate(start.RequestedVersion, 64),
            Status = VersionUploadStatus.Running,
            Stage = VersionUploadStage.Received,
            StageCode = VersionUploadStages.Code(VersionUploadStage.Received),
            StatusMessage = VersionUploadStages.Message(VersionUploadStage.Received),
            StartedAt = timeProvider.GetUtcNow()
        };
        database.VersionUploadOperations.Add(operation);
        await database.SaveChangesAsync(cancellationToken);
        return operation.Id;
    }

    public Task ReportStageAsync(
        Guid operationId,
        VersionUploadStage stage,
        CancellationToken cancellationToken) =>
        UpdateAsync(
            operationId,
            operation =>
            {
                operation.Stage = stage;
                operation.StageCode = VersionUploadStages.Code(stage);
                operation.StatusMessage = VersionUploadStages.Message(stage);
            },
            cancellationToken);

    public Task ReportCompletedAsync(
        Guid operationId,
        UploadCompletion completion,
        CancellationToken cancellationToken) =>
        UpdateAsync(
            operationId,
            operation =>
            {
                operation.Status = VersionUploadStatus.Succeeded;
                operation.Stage = VersionUploadStage.Completed;
                operation.StageCode = VersionUploadStages.Code(VersionUploadStage.Completed);
                operation.StatusMessage = VersionUploadStages.Message(VersionUploadStage.Completed);
                operation.ServerDefinitionId = completion.ServerDefinitionId;
                operation.ServerDefinitionVersionId = completion.ServerDefinitionVersionId;
                operation.CompletedAt = timeProvider.GetUtcNow();
            },
            cancellationToken);

    public Task ReportFailedAsync(
        Guid operationId,
        UploadFailure failure,
        CancellationToken cancellationToken) =>
        UpdateAsync(
            operationId,
            operation =>
            {
                operation.Status = failure.Cancelled ? VersionUploadStatus.Cancelled : VersionUploadStatus.Failed;
                operation.Stage = failure.Stage;
                operation.StageCode = VersionUploadStages.Code(failure.Stage);
                operation.StatusMessage = failure.Cancelled
                    ? "Upload cancelled."
                    : VersionUploadStages.Message(VersionUploadStage.Failed);
                operation.ErrorCode = Truncate(failure.ErrorCode, 64);
                operation.ErrorMessage = Truncate(failure.Message, 4000);
                operation.IssuesJson = JsonSerializer.Serialize(
                    failure.Issues.Take(MaxIssues), JsonOptions);
                operation.CompletedAt = timeProvider.GetUtcNow();
            },
            cancellationToken);

    public async Task<VersionUploadStatusDto?> GetAsync(
        Guid operationId,
        Guid requestingUserId,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();

        var operation = await database.VersionUploadOperations
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.Id == operationId && item.OwnerUserId == requestingUserId,
                cancellationToken);
        if (operation is null)
        {
            return null;
        }

        return new VersionUploadStatusDto(
            operation.Id,
            operation.Status,
            operation.Stage,
            operation.StageCode,
            operation.StatusMessage,
            operation.ErrorCode,
            operation.ErrorMessage,
            JsonSerializer.Deserialize<List<UploadIssue>>(operation.IssuesJson, JsonOptions) ?? [],
            operation.ServerDefinitionId,
            operation.ServerDefinitionVersionId,
            operation.StartedAt,
            operation.UpdatedAt ?? operation.CreatedAt,
            operation.CompletedAt);
    }

    private async Task UpdateAsync(
        Guid operationId,
        Action<VersionUploadOperation> apply,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();

        var operation = await database.VersionUploadOperations
            .SingleAsync(item => item.Id == operationId, cancellationToken);
        apply(operation);
        await database.SaveChangesAsync(cancellationToken);
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
