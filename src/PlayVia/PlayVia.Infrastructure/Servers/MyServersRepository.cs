using Microsoft.EntityFrameworkCore;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Servers;

// Read model of the My Servers page. All cards, including each card's latest
// operation, come from a single query; deleted instances are excluded with an
// explicit predicate (no global soft-delete filter).
public sealed class MyServersRepository(PlayViaDbContext database) : IMyServersRepository
{
    public async Task<IReadOnlyList<ServerCardEntry>> GetServersAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken) =>
        await Query(ownerUserId, serverId: null).ToListAsync(cancellationToken);

    public async Task<ServerCardEntry?> GetServerAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken) =>
        await Query(ownerUserId, serverId).FirstOrDefaultAsync(cancellationToken);

    private IQueryable<ServerCardEntry> Query(Guid ownerUserId, Guid? serverId) =>
        database.ServerInstances
            .AsNoTracking()
            .Where(instance => instance.OwnerUserId == ownerUserId && instance.DeletedAt == null)
            .Where(instance => serverId == null || instance.Id == serverId)
            .OrderByDescending(instance => instance.CreatedAt)
            .ThenByDescending(instance => instance.Id)
            .Select(instance => new ServerCardEntry(
                instance.Id,
                instance.Name,
                instance.ServerDefinitionVersion.ServerDefinition.GameId,
                instance.ServerDefinitionVersion.ServerDefinition.Game.ExternalProvider,
                instance.ServerDefinitionVersion.ServerDefinition.Game.ExternalGameId,
                instance.ServerDefinitionVersion.ServerDefinitionId,
                instance.ServerDefinitionVersion.ServerDefinition.Name,
                instance.ServerDefinitionVersionId,
                instance.ServerDefinitionVersion.Version,
                instance.DeploymentTarget.HostingMode,
                instance.DesiredState,
                instance.RuntimeState,
                instance.RuntimeId,
                instance.RunningSince,
                instance.DeletedAt,
                instance.ServerDefinitionVersion.MonitoringConfigurationJson,
                instance.CreatedAt,
                instance.Operations
                    .OrderByDescending(operation => operation.CreatedAt)
                    .ThenByDescending(operation => operation.Id)
                    .Select(operation => new ServerOperationEntry(
                        operation.Id,
                        operation.Type,
                        operation.Status,
                        operation.Stage,
                        operation.StageCode,
                        operation.StatusMessage,
                        operation.ErrorCode,
                        operation.ErrorMessage,
                        operation.IssuesJson,
                        operation.CreatedAt,
                        operation.StartedAt,
                        operation.UpdatedAt,
                        operation.CompletedAt,
                        operation.PayloadJson,
                        operation.CancellationRequestedAt))
                    .FirstOrDefault()));
}
