using Microsoft.EntityFrameworkCore;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services.Adapters;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Servers;

// Read side of server management and the metric time series. Ownership is
// part of every server query; deleted instances are excluded explicitly.
public sealed class ServerManagementRepository(
    PlayViaDbContext database,
    IMyServersRepository servers,
    IAdapterRegistryRepository registry,
    IGameMonitorRegistry monitorRegistry) : IServerManagementRepository
{
    private const int MaxSamples = 5000;

    public async Task<ServerManagementContext?> GetContextAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var card = await servers.GetServerAsync(ownerUserId, serverId, cancellationToken);
        if (card is null)
        {
            return null;
        }

        var row = await database.ServerInstances
            .AsNoTracking()
            .Where(instance => instance.Id == serverId && instance.OwnerUserId == ownerUserId && instance.DeletedAt == null)
            .Select(instance => new
            {
                instance.ServerDefinitionVersion.ServerDefinition.PublisherType,
                instance.ConfigurationJson,
                instance.ConfigurationRevision,
                instance.ServerDefinitionVersion.UserManifestJson,
                AdapterKey = instance.ServerDefinitionVersion.GameAdapter == null
                    ? null
                    : instance.ServerDefinitionVersion.GameAdapter.Key,
                instance.ServerDefinitionVersion.AdapterConfigurationJson,
                instance.ServerDefinitionVersion.FeaturesVerifiedAt,
                HostingProviderName = instance.DeploymentTarget.HostingProvider == null
                    ? null
                    : instance.DeploymentTarget.HostingProvider.Name,
                Features = instance.ServerDefinitionVersion.Features
                    .Select(feature => new VersionFeatureEntry(
                        feature.AdapterFeature.Key, feature.Verification, feature.Reason))
                    .ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var gameKey = $"{card.GameExternalProvider}:{card.GameExternalId}";
        var adapters = await registry.GetAdaptersAsync(cancellationToken);
        return new ServerManagementContext(
            card,
            row.PublisherType,
            row.ConfigurationJson,
            row.ConfigurationRevision,
            row.UserManifestJson,
            row.AdapterKey is null ? null : adapters.FirstOrDefault(adapter => adapter.Key == row.AdapterKey),
            row.AdapterConfigurationJson,
            row.FeaturesVerifiedAt,
            row.Features,
            adapters.Where(adapter => adapter.SupportedGames.Contains(gameKey)).ToArray(),
            card.LatestOperation?.CancellationRequestedAt,
            row.HostingProviderName);
    }

    public async Task<IReadOnlyList<MetricPointDto>> GetMetricSamplesAsync(
        Guid serverId,
        string metric,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken) =>
        await database.ServerMetricSamples
            .AsNoTracking()
            .Where(sample => sample.ServerInstanceId == serverId &&
                             sample.Metric == metric &&
                             sample.ObservedAt >= from &&
                             sample.ObservedAt <= to)
            .OrderBy(sample => sample.ObservedAt)
            .Take(MaxSamples)
            .Select(sample => new MetricPointDto(sample.ObservedAt, sample.Value))
            .ToListAsync(cancellationToken);

    public async Task<MetricPointDto?> GetLatestMetricSampleAsync(
        Guid serverId,
        string metric,
        CancellationToken cancellationToken) =>
        await database.ServerMetricSamples
            .AsNoTracking()
            .Where(sample => sample.ServerInstanceId == serverId && sample.Metric == metric)
            .OrderByDescending(sample => sample.ObservedAt)
            .Select(sample => new MetricPointDto(sample.ObservedAt, sample.Value))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<MetricSamplingCandidate>> GetSamplingCandidatesAsync(
        DateTimeOffset sampledBefore,
        int maxServers,
        CancellationToken cancellationToken)
    {
        var rows = await database.ServerInstances
            .AsNoTracking()
            .Where(instance => instance.DeletedAt == null &&
                               instance.RuntimeState == ServerRuntimeState.Running &&
                               instance.RuntimeId != null)
            .Where(instance => !instance.MetricSamples.Any(sample => sample.ObservedAt >= sampledBefore))
            .OrderBy(instance => instance.Id)
            .Take(maxServers)
            .Select(instance => new
            {
                instance.Id,
                instance.DeploymentTarget.HostingMode,
                instance.RuntimeId,
                instance.ServerDefinitionVersion.MonitoringConfigurationJson,
                RecordsPlayerCount = instance.ServerDefinitionVersion.Features.Any(feature =>
                    feature.AdapterFeature.Key == FeatureKeys.PlayerHistory &&
                    feature.Verification == FeatureVerification.Verified)
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new MetricSamplingCandidate(
                new ServerMonitorRequest(
                    row.Id,
                    row.HostingMode,
                    row.RuntimeId,
                    true,
                    monitorRegistry.Parse(row.MonitoringConfigurationJson).Configuration),
                row.RecordsPlayerCount))
            .ToArray();
    }

    public async Task AddMetricSamplesAsync(
        IReadOnlyList<MetricSample> samples,
        CancellationToken cancellationToken)
    {
        if (samples.Count == 0)
        {
            return;
        }

        database.ChangeTracker.Clear();
        database.ServerMetricSamples.AddRange(samples.Select(sample => new ServerMetricSample
        {
            ServerInstanceId = sample.ServerId,
            Metric = sample.Metric,
            ObservedAt = sample.ObservedAt,
            Value = sample.Value
        }));
        await database.SaveChangesAsync(cancellationToken);
        database.ChangeTracker.Clear();
    }

    public async Task<int> DeleteMetricSamplesAsync(
        DateTimeOffset olderThan,
        int maxRows,
        CancellationToken cancellationToken)
    {
        database.ChangeTracker.Clear();
        var expired = await database.ServerMetricSamples
            .Where(sample => sample.ObservedAt < olderThan)
            .OrderBy(sample => sample.Id)
            .Take(maxRows)
            .ToListAsync(cancellationToken);
        database.ServerMetricSamples.RemoveRange(expired);
        await database.SaveChangesAsync(cancellationToken);
        database.ChangeTracker.Clear();
        return expired.Count;
    }
}
