using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Servers;

// Persists operation progress on ServerOperation rows, mirroring
// DatabaseUploadProgressReporter: each call uses its own scope and DbContext,
// so pipeline failures can never roll back or accidentally save progress.
public sealed class DatabaseServerOperationProgressReporter(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider) : IServerOperationProgressReporter
{
    private const int MaxIssues = 50;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task ReportStageAsync(
        Guid operationId,
        ServerOperationStage stage,
        CancellationToken cancellationToken) =>
        UpdateAsync(
            operationId,
            operation =>
            {
                operation.Stage = stage;
                operation.StageCode = ServerOperationStages.Code(stage);
                operation.StatusMessage = ServerOperationStages.Message(operation.Type, stage);
            },
            cancellationToken);

    public Task ReportSucceededAsync(
        Guid operationId,
        string? resultJson,
        CancellationToken cancellationToken) =>
        UpdateAsync(
            operationId,
            operation =>
            {
                operation.Status = ServerOperationStatus.Succeeded;
                operation.Stage = ServerOperationStage.Completed;
                operation.StageCode = ServerOperationStages.Code(ServerOperationStage.Completed);
                operation.StatusMessage = ServerOperationStages.Message(operation.Type, ServerOperationStage.Completed);
                operation.ResultJson = resultJson;
                operation.CompletedAt = timeProvider.GetUtcNow();
            },
            cancellationToken);

    public Task ReportScheduleAsync(
        Guid operationId,
        DateTimeOffset? scheduledFor,
        CancellationToken cancellationToken) =>
        UpdateAsync(operationId, operation => operation.ScheduledFor = scheduledFor, cancellationToken);

    public Task ReportFailedAsync(
        Guid operationId,
        ServerOperationFailure failure,
        CancellationToken cancellationToken) =>
        UpdateAsync(
            operationId,
            operation =>
            {
                operation.Status = failure.Cancelled ? ServerOperationStatus.Cancelled : ServerOperationStatus.Failed;
                // The stage that failed stays visible.
                operation.Stage = failure.Stage;
                operation.StageCode = ServerOperationStages.Code(failure.Stage);
                operation.StatusMessage = failure.Cancelled
                    ? "The operation was cancelled."
                    : ServerOperationStages.Message(operation.Type, ServerOperationStage.Failed);
                operation.ErrorCode = Truncate(failure.ErrorCode, 64);
                operation.ErrorMessage = Truncate(failure.Message, 4000);
                operation.IssuesJson = JsonSerializer.Serialize(failure.Issues.Take(MaxIssues), JsonOptions);
                operation.CompletedAt = timeProvider.GetUtcNow();
            },
            cancellationToken);

    private async Task UpdateAsync(
        Guid operationId,
        Action<ServerOperation> apply,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();

        var operation = await database.ServerOperations
            .SingleAsync(item => item.Id == operationId, cancellationToken);
        apply(operation);
        await database.SaveChangesAsync(cancellationToken);
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
