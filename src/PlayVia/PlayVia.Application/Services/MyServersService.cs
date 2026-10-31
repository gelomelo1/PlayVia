using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Mappings;

namespace PlayVia.Application.Services;

// Builds the My Servers page from one database query, one batched metadata
// lookup and bounded, cached monitoring snapshots. Uptime and aggregates are
// calculated here at request time.
public sealed class MyServersService(
    IMyServersRepository repository,
    GameMetadataLookup metadata,
    IServerMonitoringService monitoring,
    IGameMonitorRegistry monitorRegistry,
    TimeProvider timeProvider) : IMyServersService
{
    public async Task<MyServersOverviewDto> GetOverviewAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken)
    {
        var entries = await repository.GetServersAsync(ownerUserId, cancellationToken);
        var cards = await ToCardsAsync(entries, cancellationToken);
        var summary = new MyServersSummaryDto(
            cards.Count,
            cards.Count(card => card.Status == ServerLifecycleStatus.Running),
            cards.Sum(card => card.Monitoring.Game.OnlinePlayers ?? 0),
            MyServersMappings.PlaceholderCost);
        return new MyServersOverviewDto(summary, cards, timeProvider.GetUtcNow());
    }

    public async Task<ServerCardDto?> GetServerAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var entry = await repository.GetServerAsync(ownerUserId, serverId, cancellationToken);
        return entry is null ? null : (await ToCardsAsync([entry], cancellationToken)).Single();
    }

    public async Task<ServerOperationProgressDto?> GetOperationAsync(
        Guid ownerUserId,
        Guid serverId,
        Guid operationId,
        CancellationToken cancellationToken) =>
        await repository.GetOperationAsync(ownerUserId, serverId, operationId, cancellationToken) is { } operation
            ? MyServersMappings.ToProgress(operation)
            : null;

    private async Task<IReadOnlyList<ServerCardDto>> ToCardsAsync(
        IReadOnlyList<ServerCardEntry> entries,
        CancellationToken cancellationToken)
    {
        var games = await metadata.GetAsync(
            entries.Select(entry => (entry.GameExternalProvider, entry.GameExternalId)),
            cancellationToken);

        var requests = entries
            .Select(entry => new ServerMonitorRequest(
                entry.Id,
                entry.HostingMode,
                entry.RuntimeId,
                MyServersMappings.Status(entry) == ServerLifecycleStatus.Running,
                monitorRegistry.Parse(entry.MonitoringConfigurationJson).Configuration))
            .ToArray();
        var snapshots = await monitoring.GetSnapshotsAsync(requests, cancellationToken);

        var now = timeProvider.GetUtcNow();
        return entries
            .Select(entry => MyServersMappings.ToCard(
                entry,
                games.GetValueOrDefault((entry.GameExternalProvider, entry.GameExternalId)),
                snapshots[entry.Id],
                now))
            .ToArray();
    }
}
