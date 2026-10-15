using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

public sealed class GameService : IGameService
{
    private const string VersionPlaceholder = "N/A";
    private readonly IGameCatalogRepository _gameCatalogRepository;
    private readonly IReadOnlyDictionary<string, IExternalGameProvider> _providers;

    public GameService(
        IGameCatalogRepository gameCatalogRepository,
        IEnumerable<IExternalGameProvider> providers)
    {
        _gameCatalogRepository = gameCatalogRepository;
        _providers = providers.ToDictionary(
            provider => provider.ProviderName,
            StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<GameDto>> GetAllAsync(
        CancellationToken cancellationToken)
    {
        var games = await _gameCatalogRepository.GetActiveGamesAsync(
            cancellationToken);
        return await EnrichAsync(games, cancellationToken);
    }

    public async Task<GameDto?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var game = await _gameCatalogRepository.GetActiveGameByIdAsync(
            id,
            cancellationToken);
        if (game is null)
        {
            return null;
        }

        var enriched = await EnrichAsync([game], cancellationToken);
        return enriched[0];
    }

    private async Task<IReadOnlyList<GameDto>> EnrichAsync(
        IReadOnlyList<GameCatalogEntry> games,
        CancellationToken cancellationToken)
    {
        var metadataByGame = new Dictionary<Guid, ExternalGameMetadata>();
        foreach (var providerGroup in games.GroupBy(
                     entry => entry.Game.ExternalProvider,
                     StringComparer.OrdinalIgnoreCase))
        {
            if (!_providers.TryGetValue(providerGroup.Key, out var provider))
            {
                throw new ExternalGameProviderException(
                    providerGroup.Key,
                    $"No game metadata provider is registered for '{providerGroup.Key}'.");
            }

            var entries = providerGroup.ToArray();
            var metadata = await provider.GetGamesAsync(
                entries.Select(entry => entry.Game.ExternalGameId).ToArray(),
                cancellationToken);

            foreach (var entry in entries)
            {
                if (metadata.TryGetValue(entry.Game.ExternalGameId, out var gameMetadata))
                {
                    metadataByGame[entry.Game.Id] = gameMetadata;
                }
            }
        }

        return games.Select(entry =>
        {
            metadataByGame.TryGetValue(entry.Game.Id, out var metadata);
            return Map(entry, metadata);
        }).ToArray();
    }

    private static GameDto Map(
        GameCatalogEntry entry,
        ExternalGameMetadata? metadata)
    {
        var tags = (metadata?.Tags ?? [])
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToArray();

        return new GameDto(
            entry.Game.Id.ToString("D"),
            metadata?.Name ?? string.Empty,
            metadata?.Description ?? string.Empty,
            tags,
            metadata?.CoverImage ?? string.Empty,
            metadata?.BannerImage ?? string.Empty,
            [VersionPlaceholder],
            metadata?.Genre ?? string.Empty,
            entry.OfficialDefinitionCount,
            entry.CommunityDefinitionCount);
    }
}
