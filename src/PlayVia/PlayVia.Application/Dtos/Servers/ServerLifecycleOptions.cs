namespace PlayVia.Application.Dtos.Servers;

// Bound from the "ServerLifecycle" configuration section.
public sealed class ServerLifecycleOptions
{
    public const string SectionName = "ServerLifecycle";

    // Test hosting runs untrusted package containers on the backend machine;
    // it is meant for development and must be enabled explicitly.
    public bool TestHostingEnabled { get; set; }

    // Upper bound for one operation; recovery treats older running work as interrupted.
    public TimeSpan OperationTimeout { get; set; } = TimeSpan.FromMinutes(20);
    public TimeSpan ReadinessTimeout { get; set; } = TimeSpan.FromMinutes(10);
    public TimeSpan CleanupTimeout { get; set; } = TimeSpan.FromMinutes(2);

    // Pending work this old is dispatched again; running work this old is recovered.
    public TimeSpan PendingRedispatchAge { get; set; } = TimeSpan.FromMinutes(1);
    public TimeSpan StaleRunningAge { get; set; } = TimeSpan.FromMinutes(25);

    public TimeSpan MonitoringCacheDuration { get; set; } = TimeSpan.FromSeconds(10);
    public TimeSpan MonitoringTimeout { get; set; } = TimeSpan.FromSeconds(4);
    public int MaxConcurrentMonitoringRequests { get; set; } = 4;

    public void Validate()
    {
        if (OperationTimeout <= TimeSpan.Zero || ReadinessTimeout <= TimeSpan.Zero ||
            ReadinessTimeout >= OperationTimeout || CleanupTimeout <= TimeSpan.Zero ||
            PendingRedispatchAge <= TimeSpan.Zero || StaleRunningAge <= OperationTimeout ||
            MonitoringCacheDuration < TimeSpan.Zero || MonitoringTimeout <= TimeSpan.Zero ||
            MaxConcurrentMonitoringRequests <= 0)
        {
            throw new InvalidOperationException("ServerLifecycle configuration is invalid.");
        }
    }
}
