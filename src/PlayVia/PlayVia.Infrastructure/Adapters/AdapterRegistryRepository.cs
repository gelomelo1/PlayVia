using Microsoft.EntityFrameworkCore;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Adapters;

public sealed class AdapterRegistryRepository(PlayViaDbContext database) : IAdapterRegistryRepository
{
    public async Task<RegisteredAdapter?> FindAdapterAsync(string key, CancellationToken cancellationToken) =>
        await Project(database.GameAdapters.AsNoTracking().Where(adapter => adapter.Key == key))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<RegisteredAdapter>> GetAdaptersAsync(CancellationToken cancellationToken) =>
        await Project(database.GameAdapters.AsNoTracking().OrderBy(adapter => adapter.Key))
            .ToListAsync(cancellationToken);

    // Filters and ordering are applied to entities before this projection.
    private static IQueryable<RegisteredAdapter> Project(IQueryable<GameAdapter> adapters) =>
        adapters
            .Select(adapter => new RegisteredAdapter(
                adapter.Id,
                adapter.Key,
                adapter.Name,
                adapter.Status,
                adapter.SupportedGames,
                adapter.Features
                    .OrderBy(feature => feature.DisplayOrder)
                    .ThenBy(feature => feature.Key)
                    .Select(feature => new RegisteredFeature(
                        feature.Id,
                        feature.Key,
                        feature.Name,
                        feature.Description,
                        feature.Category,
                        feature.Kind,
                        feature.DisplayOrder,
                        feature.Status,
                        feature.Requirements,
                        feature.Unit))
                    .ToList()));
}
