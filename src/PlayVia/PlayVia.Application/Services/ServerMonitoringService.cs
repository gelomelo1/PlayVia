using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

// Point-in-time monitoring snapshots for many servers. Snapshots are cached
// briefly per server (and shared by concurrent requests), runtime calls are
// bounded by a global concurrency limit and a per-call timeout, and one
// server's failure only affects that server's snapshot. Nothing here writes
// lifecycle state: monitoring availability is reported separately.
public sealed class ServerMonitoringService(
    IEnumerable<IContainerMonitor> containerMonitors,
    IGameMonitorRegistry gameMonitors,
    ServerLifecycleOptions options,
    TimeProvider timeProvider,
    ILogger<ServerMonitoringService> logger) : IServerMonitoringService, IDisposable
{
    private readonly IReadOnlyList<IContainerMonitor> monitors = containerMonitors.ToArray();
    private readonly ConcurrentDictionary<Guid, CacheEntry> cache = new();
    private readonly SemaphoreSlim gate = new(options.MaxConcurrentMonitoringRequests);

    public async Task<IReadOnlyDictionary<Guid, ServerMonitoringSnapshot>> GetSnapshotsAsync(
        IReadOnlyList<ServerMonitorRequest> requests,
        CancellationToken cancellationToken)
    {
        Prune();
        var results = await Task.WhenAll(requests.Select(async request =>
            (request.ServerInstanceId, Snapshot: await GetAsync(request, cancellationToken))));
        return results.ToDictionary(item => item.ServerInstanceId, item => item.Snapshot);
    }

    private Task<ServerMonitoringSnapshot> GetAsync(ServerMonitorRequest request, CancellationToken cancellationToken)
    {
        var gameType = request.Configuration?.Game?.Type;
        if (!request.IsRunning)
        {
            return Task.FromResult(new ServerMonitoringSnapshot(
                new ContainerMonitorSnapshot(MonitoringAvailability.NotRunning, "The server is not running.", null, null),
                GameMonitorSnapshot.Unavailable(MonitoringAvailability.NotRunning, "The server is not running."),
                gameType));
        }

        var key = $"{request.HostingMode}|{request.RuntimeId}|{gameType}";
        var now = timeProvider.GetUtcNow();
        var entry = cache.AddOrUpdate(
            request.ServerInstanceId,
            _ => new CacheEntry(key, now, ComputeAsync(request)),
            (_, existing) => existing.Key == key && now - existing.CreatedAt < options.MonitoringCacheDuration
                ? existing
                : new CacheEntry(key, now, ComputeAsync(request)));
        return entry.Snapshot.WaitAsync(cancellationToken);
    }

    // Not bound to a caller's cancellation: the result is shared through the cache.
    private async Task<ServerMonitoringSnapshot> ComputeAsync(ServerMonitorRequest request)
    {
        await gate.WaitAsync();
        try
        {
            var container = await GetContainerAsync(request);
            var game = await GetGameAsync(request, container);
            return new ServerMonitoringSnapshot(container, game, request.Configuration?.Game?.Type);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<ContainerMonitorSnapshot> GetContainerAsync(ServerMonitorRequest request)
    {
        var monitor = monitors.FirstOrDefault(item => item.Supports(request.HostingMode));
        if (monitor is null)
        {
            return new ContainerMonitorSnapshot(
                MonitoringAvailability.NotSupported,
                "Container monitoring is not available for this hosting mode.",
                null,
                null);
        }

        using var timeout = new CancellationTokenSource(options.MonitoringTimeout);
        try
        {
            return await monitor.GetSnapshotAsync(request, timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            return new ContainerMonitorSnapshot(
                MonitoringAvailability.Timeout,
                "Container information did not arrive in time.",
                null,
                timeProvider.GetUtcNow());
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Container monitoring of server {ServerId} failed.", request.ServerInstanceId);
            return new ContainerMonitorSnapshot(
                MonitoringAvailability.Unavailable,
                "Container information is temporarily unavailable.",
                null,
                timeProvider.GetUtcNow());
        }
    }

    private async Task<GameMonitorSnapshot> GetGameAsync(
        ServerMonitorRequest request,
        ContainerMonitorSnapshot container)
    {
        if (request.Configuration?.Game is not { } configuration)
        {
            return GameMonitorSnapshot.Unavailable(
                MonitoringAvailability.NotConfigured,
                "This server definition does not provide game monitoring.");
        }

        var monitor = gameMonitors.Find(configuration.Type);
        if (monitor is null)
        {
            return GameMonitorSnapshot.Unavailable(
                MonitoringAvailability.NotSupported,
                "The configured game monitor is not supported.");
        }

        if (container.Availability != MonitoringAvailability.Available || container.Observation is null)
        {
            return GameMonitorSnapshot.Unavailable(
                container.Availability == MonitoringAvailability.NotSupported
                    ? MonitoringAvailability.NotSupported
                    : MonitoringAvailability.Unavailable,
                "Game information is unavailable because the container could not be inspected.");
        }

        var endpoint = container.Observation.Services
            .Where(service => service.Service == configuration.Service)
            .SelectMany(service => service.Endpoints)
            .FirstOrDefault(item => item.ContainerPort == configuration.Port);
        if (endpoint is null)
        {
            return GameMonitorSnapshot.Unavailable(
                MonitoringAvailability.Unreachable,
                "The game port is not reachable from PlayVia.",
                timeProvider.GetUtcNow());
        }

        using var timeout = new CancellationTokenSource(options.MonitoringTimeout);
        try
        {
            return await monitor.GetSnapshotAsync(
                new GameMonitorEndpoint(endpoint.Host, endpoint.Port),
                configuration.Settings,
                timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            return GameMonitorSnapshot.Unavailable(
                MonitoringAvailability.Timeout,
                "The game server did not answer in time.",
                timeProvider.GetUtcNow());
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Game monitoring of server {ServerId} failed.", request.ServerInstanceId);
            return GameMonitorSnapshot.Unavailable(
                MonitoringAvailability.Unavailable,
                "Game information is temporarily unavailable.",
                timeProvider.GetUtcNow());
        }
    }

    private void Prune()
    {
        var cutoff = timeProvider.GetUtcNow() - options.MonitoringCacheDuration * 6;
        foreach (var (id, entry) in cache)
        {
            if (entry.CreatedAt < cutoff)
            {
                cache.TryRemove(new KeyValuePair<Guid, CacheEntry>(id, entry));
            }
        }
    }

    public void Dispose() => gate.Dispose();

    private sealed record CacheEntry(string Key, DateTimeOffset CreatedAt, Task<ServerMonitoringSnapshot> Snapshot);
}
