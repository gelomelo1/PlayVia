using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Servers;

// MOCK backup service: it records that a backup was requested and never reads,
// copies, modifies or deletes any server data. Records are labelled as mock
// and cannot be restored. Replace this class to introduce real backups.
public sealed class MockServerBackupService(IServiceScopeFactory scopeFactory) : IServerBackupService
{
    public bool IsMock => true;

    public async Task<Guid> CreateAsync(
        Guid serverId,
        Guid? operationId,
        string reason,
        CancellationToken cancellationToken)
    {
        // Own scope: the record commits independently of the caller's work.
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        var backup = new ServerBackup
        {
            ServerInstanceId = serverId,
            ServerOperationId = operationId,
            Status = ServerBackupStatus.MockRecorded,
            Reason = reason.Length <= 300 ? reason : reason[..300],
            IsMock = true
        };
        database.ServerBackups.Add(backup);
        await database.SaveChangesAsync(cancellationToken);
        return backup.Id;
    }

    public async Task<IReadOnlyList<ServerBackupDto>> ListAsync(Guid serverId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        return await database.ServerBackups
            .AsNoTracking()
            .Where(backup => backup.ServerInstanceId == serverId)
            .OrderByDescending(backup => backup.CreatedAt)
            .Take(100)
            .Select(backup => new ServerBackupDto(
                backup.Id, backup.Status, backup.Reason, backup.IsMock, backup.ServerOperationId, backup.CreatedAt))
            .ToListAsync(cancellationToken);
    }
}
