namespace PlayVia.Domain.Entities;

// One recorded observation of a server metric (for example the player count).
// High-volume time-series data: it has no audit fields or row version, and is
// removed after the configured retention period.
public sealed class ServerMetricSample
{
    public long Id { get; set; }

    public Guid ServerInstanceId { get; set; }

    // Stable metric key, e.g. "player-count".
    public string Metric { get; set; } = string.Empty;

    public DateTimeOffset ObservedAt { get; set; }
    public double Value { get; set; }

    public ServerInstance ServerInstance { get; set; } = null!;
}
