using System.Collections.Concurrent;
using PlayVia.Application.Dtos.Servers;

namespace PlayVia.Application.Services;

// Shares one live-metrics read per server for a short time, so several open
// pages or fast polling never multiply console commands against a server.
public sealed class ServerMetricsCache(ServerLifecycleOptions options, TimeProvider timeProvider)
{
    private readonly ConcurrentDictionary<Guid, Entry> entries = new();

    public Task<ServerMetricsDto> GetOrAddAsync(
        Guid serverId,
        string key,
        Func<Task<ServerMetricsDto>> factory)
    {
        var now = timeProvider.GetUtcNow();
        foreach (var (id, stale) in entries)
        {
            if (now - stale.CreatedAt > options.MonitoringCacheDuration * 6)
            {
                entries.TryRemove(new KeyValuePair<Guid, Entry>(id, stale));
            }
        }

        var entry = entries.AddOrUpdate(
            serverId,
            _ => new Entry(key, now, factory()),
            (_, existing) => existing.Key == key &&
                             now - existing.CreatedAt < options.MonitoringCacheDuration &&
                             !existing.Value.IsFaulted
                ? existing
                : new Entry(key, now, factory()));
        return entry.Value;
    }

    private sealed record Entry(string Key, DateTimeOffset CreatedAt, Task<ServerMetricsDto> Value);
}
