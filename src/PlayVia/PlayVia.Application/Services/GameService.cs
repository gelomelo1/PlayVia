using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Mappings;

namespace PlayVia.Application.Services;

public sealed class GameService : IGameService
{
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

    public async Task<IReadOnlyList<GameSummaryDto>> GetAllAsync(
        CancellationToken cancellationToken)
    {
        var games = await _gameCatalogRepository.GetActiveGamesAsync(
            cancellationToken);
        var metadataByGame = await GetMetadataAsync(
            games.Select(game => (game.Id, game.ExternalProvider, game.ExternalGameId)),
            cancellationToken);

        return games.Select(game =>
            GameMappings.ToSummary(game, GetMetadata(metadataByGame, game.Id))).ToArray();
    }

    public async Task<GameDetailsDto?> GetDetailsByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var game = await _gameCatalogRepository.GetActiveGameDetailsByIdAsync(
            id,
            cancellationToken);
        if (game is null)
        {
            return null;
        }

        var metadataByGame = await GetMetadataAsync(
            [(game.Game.Id, game.Game.ExternalProvider, game.Game.ExternalGameId)],
            cancellationToken);
        var metadata = GetMetadata(metadataByGame, game.Game.Id);
        return GameMappings.ToDetails(game, metadata);
    }

    public async Task<CreateServerWithGameDto?> GetCreateServerDataAsync(
        Guid gameId,
        CancellationToken cancellationToken)
    {
        var game = await _gameCatalogRepository.GetCreateServerDataByGameAsync(
            gameId,
            cancellationToken);
        if (game is null)
        {
            return null;
        }

        var metadata = await GetMetadataAsync(
            [(game.Id, game.ExternalProvider, game.ExternalGameId)],
            cancellationToken);
        return CreateServerWizardMappings.ToWithGame(
            game,
            GetMetadata(metadata, game.Id));
    }

    private async Task<Dictionary<Guid, ExternalGameMetadata>> GetMetadataAsync(
        IEnumerable<(Guid Id, string ProviderName, string ExternalGameId)> games,
        CancellationToken cancellationToken)
    {
        var entries = games.ToArray();
        var metadataByGame = new Dictionary<Guid, ExternalGameMetadata>();
        foreach (var providerGroup in entries.GroupBy(
                     game => game.ProviderName,
                     StringComparer.OrdinalIgnoreCase))
        {
            if (!_providers.TryGetValue(providerGroup.Key, out var provider))
            {
                throw new ExternalGameProviderException(
                    providerGroup.Key,
                    $"No game metadata provider is registered for '{providerGroup.Key}'.");
            }

            var providerGames = providerGroup.ToArray();
            var metadata = await provider.GetGamesAsync(
                providerGames.Select(game => game.ExternalGameId).ToArray(),
                cancellationToken);

            foreach (var game in providerGames)
            {
                if (metadata.TryGetValue(game.ExternalGameId, out var gameMetadata))
                {
                    metadataByGame[game.Id] = gameMetadata;
                }
            }
        }

        return metadataByGame;
    }

    private static ExternalGameMetadata? GetMetadata(
        IReadOnlyDictionary<Guid, ExternalGameMetadata> metadataByGame,
        Guid gameId)
    {
        metadataByGame.TryGetValue(gameId, out var metadata);
        return metadata;
    }
}
