using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Services;

public sealed class PendingRegistrationCleanupJob(
    PlayViaDbContext database,
    ILogger<PendingRegistrationCleanupJob> logger) : IPendingRegistrationCleanupJob
{
    [Queue("default")]
    [AutomaticRetry(Attempts = 3)]
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var cutoff = DateTimeOffset.UtcNow - PendingRegistration.RegistrationLifetime;
        var deleted = 0;
        int batchCount;
        do
        {
            var batch = await database.PendingRegistrations
                .Where(item => item.CreatedAt <= cutoff)
                .OrderBy(item => item.CreatedAt)
                .Take(500)
                .ExecuteDeleteAsync(cancellationToken);
            batchCount = batch;
            deleted += batch;
        }
        while (batchCount == 500);

        logger.LogInformation(
            "Removed {PendingRegistrationCount} expired pending registrations.",
            deleted);
    }
}
