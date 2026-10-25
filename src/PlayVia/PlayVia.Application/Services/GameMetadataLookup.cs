using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

// Batched, failure-tolerant game metadata for server and draft lists: an
// unavailable metadata provider degrades names and images, not the page.
public sealed class GameMetadataLookup(
    IEnumerable<IExternalGameProvider> providers,
    ILogger<GameMetadataLookup> logger)
{
    private readonly IReadOnlyDictionary<string, IExternalGameProvider> providersByName =
        providers.ToDictionary(provider => provider.ProviderName, StringComparer.OrdinalIgnoreCase);

    public async Task<IReadOnlyDictionary<(string Provider, string ExternalId), ExternalGameMetadata>> GetAsync(
        IEnumerable<(string Provider, string ExternalId)> games,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<(string, string), ExternalGameMetadata>();
        foreach (var group in games.Distinct().GroupBy(item => item.Provider, StringComparer.OrdinalIgnoreCase))
        {
            if (!providersByName.TryGetValue(group.Key, out var provider))
            {
                continue;
            }

            try
            {
                var metadata = await provider.GetGamesAsync(
                    group.Select(item => item.ExternalId).ToArray(),
                    cancellationToken);
                foreach (var (externalId, value) in metadata)
                {
                    result[(group.Key, externalId)] = value;
                }
            }
            catch (ExternalGameProviderException exception)
            {
                logger.LogWarning(exception, "Game metadata from {Provider} is unavailable.", group.Key);
            }
        }

        return result;
    }
}
