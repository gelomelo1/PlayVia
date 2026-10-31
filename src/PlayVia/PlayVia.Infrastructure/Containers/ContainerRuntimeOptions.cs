namespace PlayVia.Infrastructure.Containers;

// Bound from the "ContainerRuntime" configuration section. The defaults are the
// documented smoke-test security and resource policy.
public sealed class ContainerRuntimeOptions
{
    public const string SectionName = "ContainerRuntime";

    public string DockerExecutable { get; set; } = "docker";

    // Docker Engine API endpoint for terminal sessions (unix:///path or
    // tcp://host:port); empty uses DOCKER_HOST, otherwise the local socket.
    public string? DockerEngineEndpoint { get; set; }

    public TimeSpan StartTimeout { get; set; } = TimeSpan.FromMinutes(10);
    public TimeSpan CommandTimeout { get; set; } = TimeSpan.FromMinutes(2);
    public TimeSpan ProbeInterval { get; set; } = TimeSpan.FromSeconds(2);

    public long MemoryLimitBytes { get; set; } = 2L * 1024 * 1024 * 1024;
    public double CpuLimit { get; set; } = 2.0;
    public int PidsLimit { get; set; } = 512;
    public int StopGracePeriodSeconds { get; set; } = 10;

    // Smoke-test containers can reach the internet by default because game
    // images commonly download server files at startup. Set to false to place
    // every network in 'internal' mode (no external connectivity).
    public bool AllowOutboundNetwork { get; set; } = true;

    // Address of the loopback-published probe ports as seen by the PlayVia process.
    public string ProbeHost { get; set; } = "127.0.0.1";

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(DockerExecutable) ||
            StartTimeout <= TimeSpan.Zero || CommandTimeout <= TimeSpan.Zero ||
            ProbeInterval <= TimeSpan.Zero || MemoryLimitBytes < 64L * 1024 * 1024 ||
            CpuLimit <= 0 || PidsLimit <= 0 || StopGracePeriodSeconds < 0 ||
            string.IsNullOrWhiteSpace(ProbeHost))
        {
            throw new InvalidOperationException("ContainerRuntime configuration is invalid.");
        }
    }
}
