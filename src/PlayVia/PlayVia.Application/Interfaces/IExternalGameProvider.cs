using PlayVia.Application.Dtos.Games;

namespace PlayVia.Application.Interfaces;

public interface IExternalGameProvider
{
    string ProviderName { get; }

    Task<IReadOnlyDictionary<string, ExternalGameMetadata>> GetGamesAsync(
        IReadOnlyCollection<string> externalGameIds,
        CancellationToken cancellationToken);
}
