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

    // Time a graceful stop gives the game to save before it is killed.
    public TimeSpan GracefulStopTimeout { get; set; } = TimeSpan.FromSeconds(60);

    // Length of the in-game countdown before a warned stop or restart.
    public TimeSpan ShutdownWarningDuration { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan ConsoleCommandTimeout { get; set; } = TimeSpan.FromSeconds(10);
    public TimeSpan FileCommandTimeout { get; set; } = TimeSpan.FromMinutes(2);
    public int MaxConsoleOutputCharacters { get; set; } = 8000;

    // Upper bound for listing a server's mods or worlds in a request,
    // including inspecting the runtime and a temporary utility container.
    public TimeSpan ContentListingTimeout { get; set; } = TimeSpan.FromSeconds(45);

    // Metric history (player count, CPU and memory): at most one sample set
    // per server per interval, kept for the retention period; each collector
    // run handles a bounded batch.
    public TimeSpan MetricSampleInterval { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan MetricRetention { get; set; } = TimeSpan.FromDays(7);
    public int MaxHistoryServersPerRun { get; set; } = 50;

    // Lines returned by one server log request.
    public int MaxLogLines { get; set; } = 500;

    public void Validate()
    {
        if (OperationTimeout <= TimeSpan.Zero || ReadinessTimeout <= TimeSpan.Zero ||
            ReadinessTimeout >= OperationTimeout || CleanupTimeout <= TimeSpan.Zero ||
            PendingRedispatchAge <= TimeSpan.Zero || StaleRunningAge <= OperationTimeout ||
            MonitoringCacheDuration < TimeSpan.Zero || MonitoringTimeout <= TimeSpan.Zero ||
            MaxConcurrentMonitoringRequests <= 0 ||
            GracefulStopTimeout <= TimeSpan.Zero || ShutdownWarningDuration < TimeSpan.Zero ||
            ShutdownWarningDuration + GracefulStopTimeout + ReadinessTimeout >= OperationTimeout ||
            ConsoleCommandTimeout <= TimeSpan.Zero || FileCommandTimeout <= TimeSpan.Zero ||
            MaxConsoleOutputCharacters <= 0 || ContentListingTimeout <= TimeSpan.Zero ||
            MetricSampleInterval < TimeSpan.FromMinutes(1) || MetricRetention < TimeSpan.FromDays(1) ||
            MaxHistoryServersPerRun <= 0 || MaxLogLines is < 1 or > 1000)
        {
            throw new InvalidOperationException("ServerLifecycle configuration is invalid.");
        }
    }
}
