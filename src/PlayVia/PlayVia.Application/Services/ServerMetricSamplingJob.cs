using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

// Records the history behind the Performance tab: CPU and memory of every
// running server (from the hosting runtime) and the player count of servers
// whose version verified player history. Each run handles a bounded batch of
// servers whose newest sample is older than the interval, writes only real
// observations (an unreachable server produces no sample, not a zero) and
// prunes samples past retention.
public sealed class ServerMetricSamplingJob(
    IServerManagementRepository repository,
    IServerMonitoringService monitoring,
    ServerLifecycleOptions options,
    TimeProvider timeProvider,
    ILogger<ServerMetricSamplingJob> logger) : IServerMetricSamplingJob
{
    private const int MaxDeletedRowsPerRun = 10_000;

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var candidates = await repository.GetSamplingCandidatesAsync(
            // A little slack so a one-minute schedule does not skip a due sample.
            now - options.MetricSampleInterval + TimeSpan.FromSeconds(30),
            options.MaxHistoryServersPerRun,
            cancellationToken);

        if (candidates.Count > 0)
        {
            var snapshots = await monitoring.GetSnapshotsAsync(
                candidates.Select(candidate => candidate.Request).ToArray(), cancellationToken);
            var samples = new List<MetricSample>();
            foreach (var candidate in candidates)
            {
                if (!snapshots.TryGetValue(candidate.Request.ServerInstanceId, out var snapshot))
                {
                    continue;
                }

                samples.AddRange(Samples(candidate, snapshot, now));
            }

            await repository.AddMetricSamplesAsync(samples, cancellationToken);
            logger.LogDebug("Recorded {Recorded} metric samples for {Candidates} servers.", samples.Count, candidates.Count);
        }

        await repository.DeleteMetricSamplesAsync(now - options.MetricRetention, MaxDeletedRowsPerRun, cancellationToken);
    }

    private static IEnumerable<MetricSample> Samples(
        MetricSamplingCandidate candidate,
        ServerMonitoringSnapshot snapshot,
        DateTimeOffset now)
    {
        var id = candidate.Request.ServerInstanceId;
        var container = snapshot.Container;
        if (container is { Availability: MonitoringAvailability.Available, Observation.Usage: { } usage })
        {
            var observedAt = container.ObservedAt ?? now;
            if (usage.CpuPercent is { } cpu)
            {
                yield return new MetricSample(id, ServerMetrics.CpuPercent, observedAt, cpu);
            }

            if (usage.MemoryUsageBytes is { } memory)
            {
                yield return new MetricSample(id, ServerMetrics.MemoryBytes, observedAt, memory);
            }
        }

        if (candidate.RecordsPlayerCount &&
            snapshot.Game is { Availability: MonitoringAvailability.Available, OnlinePlayers: { } players } game)
        {
            yield return new MetricSample(id, ServerMetrics.PlayerCount, game.ObservedAt ?? now, players);
        }
    }
}
