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
    }
}
