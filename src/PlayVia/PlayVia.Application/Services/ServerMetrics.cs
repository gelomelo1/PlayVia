namespace PlayVia.Application.Services;

// Recorded time series. The player count comes from the adapter's verified
// player-history feature; CPU and memory come from the hosting runtime and do
// not depend on the game adapter.
public static class ServerMetrics
{
    public const string PlayerCount = "player-count";
    public const string CpuPercent = "cpu-percent";
    public const string MemoryBytes = "memory-bytes";

    public sealed record Descriptor(string Key, string Label, string Unit);

    public static readonly IReadOnlyDictionary<string, Descriptor> All = new Dictionary<string, Descriptor>(StringComparer.Ordinal)
    {
        [PlayerCount] = new(PlayerCount, "Players online", "players"),
        [CpuPercent] = new(CpuPercent, "CPU usage", "% of one CPU core"),
        [MemoryBytes] = new(MemoryBytes, "Memory usage", "bytes")
    };
}
