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

    public async Task<CreateServerWithDefinitionDto?> GetCreateServerDataAsync(
        Guid gameId,
        Guid serverDefinitionId,
        CancellationToken cancellationToken)
    {
        var entry = await serverDefinitionRepository.GetCreateServerDataByDefinitionAsync(
            gameId,
            serverDefinitionId,
            cancellationToken);
        if (entry is null)
        {
            return null;
        }

        var metadata = await GetGameMetadataAsync(entry, cancellationToken);
        var definition = entry.ServerDefinitions.Single();
        return CreateServerWizardMappings.ToWithDefinition(
            entry,
            definition,
            metadata);
    }

    public async Task<CreateServerWithVersionDto?> GetCreateServerDataByVersionAsync(
        Guid gameId,
        Guid serverDefinitionId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var entry = await serverDefinitionRepository.GetCreateServerDataByVersionAsync(
            gameId,
            serverDefinitionId,
            versionId,
            cancellationToken);
        if (entry is null)
        {
            return null;
        }

        var metadata = await GetGameMetadataAsync(entry, cancellationToken);
        var definition = entry.ServerDefinitions.Single();
        var version = definition.Versions.Single();
        return CreateServerWizardMappings.ToWithVersion(
            entry,
            definition,
            version,
            metadata);
    }

    private async Task<ExternalGameMetadata?> GetGameMetadataAsync(
        CreateServerGameEntry entry,
        CancellationToken cancellationToken)
    {
        if (!providersByName.TryGetValue(entry.ExternalProvider, out var provider))
        {
            throw new ExternalGameProviderException(
                entry.ExternalProvider,
                $"No game metadata provider is registered for '{entry.ExternalProvider}'.");
        }

        var metadata = await provider.GetGamesAsync(
            [entry.ExternalGameId],
            cancellationToken);
        metadata.TryGetValue(entry.ExternalGameId, out var gameMetadata);
        return gameMetadata;
    }
}
