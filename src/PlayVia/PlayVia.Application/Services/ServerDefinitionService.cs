using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Mappings;

namespace PlayVia.Application.Services;

public sealed class ServerDefinitionService(
    IServerDefinitionRepository serverDefinitionRepository,
    IEnumerable<IExternalGameProvider> providers) : IServerDefinitionService
{
    private readonly IReadOnlyDictionary<string, IExternalGameProvider> providersByName =
        providers.ToDictionary(
            provider => provider.ProviderName,
            StringComparer.OrdinalIgnoreCase);

    public async Task<ServerDefinitionDetailsDto?> GetDetailsAsync(
        Guid gameId,
        Guid serverDefinitionId,
        CancellationToken cancellationToken)
    {
        var definition = await serverDefinitionRepository.GetPublicDetailsAsync(
            gameId,
            serverDefinitionId,
            cancellationToken);
        if (definition is null)
        {
            return null;
        }

        if (!providersByName.TryGetValue(
                definition.GameExternalProvider,
                out var provider))
        {
            throw new ExternalGameProviderException(
                definition.GameExternalProvider,
                $"No game metadata provider is registered for '{definition.GameExternalProvider}'.");
        }

        var metadata = await provider.GetGamesAsync(
            [definition.GameExternalId],
            cancellationToken);
        metadata.TryGetValue(definition.GameExternalId, out var gameMetadata);

        return ServerDefinitionMappings.ToDetails(definition, gameMetadata);
    }
}
