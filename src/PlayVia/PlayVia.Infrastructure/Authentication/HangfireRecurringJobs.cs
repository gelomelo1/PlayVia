using Hangfire;
using Microsoft.Extensions.Configuration;
using PlayVia.Application.Interfaces;

namespace PlayVia.Infrastructure.Authentication;

public static class HangfireRecurringJobs
{
    public static void Register(IRecurringJobManager recurringJobManager, IConfiguration configuration)
    {
        var cron = configuration["BackgroundJobs:DailyMaintenanceCron"] ?? "0 3 * * *";
        var timeZoneId = configuration["BackgroundJobs:TimeZone"] ?? "UTC";
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);

        recurringJobManager.AddOrUpdate<IPendingRegistrationCleanupJob>(
            "playvia:pending-registration-cleanup",
            job => job.ExecuteAsync(CancellationToken.None),
            cron,
            new RecurringJobOptions { TimeZone = timeZone });

        recurringJobManager.AddOrUpdate<IServerOperationRecoveryJob>(
            "playvia:server-operation-recovery",
            "servers",
            job => job.ExecuteAsync(CancellationToken.None),
            Cron.Minutely(),
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

        // Bounded per run; samples are written at most once per configured interval.
        recurringJobManager.AddOrUpdate<IPlayerHistoryJob>(
            "playvia:player-history",
            "default",
            job => job.ExecuteAsync(CancellationToken.None),
            Cron.Minutely(),
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    }
}
