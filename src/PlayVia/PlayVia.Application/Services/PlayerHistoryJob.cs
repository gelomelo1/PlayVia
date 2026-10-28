using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services.Adapters;

namespace PlayVia.Application.Services;

// Records the player count of running servers whose version verified player
// history. Each run handles a bounded batch of servers whose newest sample is
// older than the interval, writes only real observations (an unreachable
// server produces no sample, not a zero) and prunes samples past retention.
public sealed class PlayerHistoryJob(
    IServerManagementRepository repository,
    IServerMonitoringService monitoring,
    ServerLifecycleOptions options,
    TimeProvider timeProvider,
    ILogger<PlayerHistoryJob> logger) : IPlayerHistoryJob
{
    private const int MaxDeletedRowsPerRun = 10_000;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var candidates = await repository.GetSamplingCandidatesAsync(
            FeatureKeys.PlayerHistory,
            ServerManagementService.PlayerCountMetric,
            // A little slack so a one-minute schedule does not skip a due sample.
            now - options.PlayerHistoryInterval + TimeSpan.FromSeconds(30),
            options.MaxHistoryServersPerRun,
            cancellationToken);

        if (candidates.Count > 0)
        {
            var snapshots = await monitoring.GetSnapshotsAsync(candidates, cancellationToken);
            var samples = snapshots
                .Where(item => item.Value.Game is { Availability: MonitoringAvailability.Available, OnlinePlayers: not null })
                .Select(item => (item.Key, item.Value.Game.ObservedAt ?? now, (double)item.Value.Game.OnlinePlayers!.Value))
                .ToArray();
            await repository.AddMetricSamplesAsync(ServerManagementService.PlayerCountMetric, samples, cancellationToken);
            logger.LogDebug(
                "Recorded {Recorded} of {Candidates} player-count samples.", samples.Length, candidates.Count);
        }

        await repository.DeleteMetricSamplesAsync(now - options.MetricRetention, MaxDeletedRowsPerRun, cancellationToken);
    }
}
