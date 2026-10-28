using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services.Adapters;

// The adapter implementations available in code, by registry key.
public sealed class GameAdapterRegistry : IGameAdapterRegistry
{
    private readonly Dictionary<string, IGameAdapter> adapters;

    public GameAdapterRegistry(IEnumerable<IGameAdapter> adapters)
    {
        this.adapters = new Dictionary<string, IGameAdapter>(StringComparer.Ordinal);
        foreach (var adapter in adapters)
        {
            if (!this.adapters.TryAdd(adapter.Key, adapter))
            {
                throw new InvalidOperationException($"The game adapter '{adapter.Key}' is registered twice.");
            }
        }
    }

    public IGameAdapter? Find(string key) => adapters.GetValueOrDefault(key);

    public IReadOnlyCollection<IGameAdapter> All => adapters.Values;
}
