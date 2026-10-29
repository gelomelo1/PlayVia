using PlayVia.Application.Dtos.Servers;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Mappings;

// Describes where a server runs and how it is reached. Every value is either
// known from the runtime or an explicit statement that it is not; nothing is
// filled in to look complete.
public static class ServerHostingMappings
{
    public static ServerHostingDto Describe(HostingMode mode, string? providerName) => mode switch
    {
        HostingMode.Test => new ServerHostingDto(
            mode,
            "Local test runtime (Docker on the PlayVia server)",
            "Local machine (development environment)",
            "Local Docker runtime",
            new ServerBillingDto(false, null, null, "Not billed: test servers run locally for development.")),
        HostingMode.Local => new ServerHostingDto(
            mode,
            "Local machine (PlayVia agent)",
            "Your local machine",
            "Your local machine",
            new ServerBillingDto(false, null, null, "Not billed: local servers run on your own machine.")),
        HostingMode.Byoc => new ServerHostingDto(
            mode,
            providerName is { Length: > 0 }
                ? providerName
                : "Not known yet: the cloud provider integration is not implemented",
            "Not known yet: the cloud provider integration is not implemented",
            "Not known yet: the cloud provider integration is not implemented",
            new ServerBillingDto(false, null, null,
                "Not available: PlayVia has no access to your cloud provider's billing.")),
        HostingMode.PlayViaHosted => new ServerHostingDto(
            mode,
            "PlayVia Hosted (managed by PlayVia)",
            "Not available: PlayVia Hosted regions are not implemented yet",
            "Not available: PlayVia Hosted instances are not implemented yet",
            new ServerBillingDto(false, null, null, "Not available: billing is not implemented yet.")),
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
    };

    // The endpoint of the server's game port (the readiness service and port),
    // only while the runtime reports it running and published.
    public static ServerConnectionDto Connection(
        HostingMode mode,
        ServerLifecycleStatus status,
        ServerReadiness readiness,
        ContainerMonitorSnapshot container)
    {
        var note = mode == HostingMode.Test
            ? "Test servers publish their port on the loopback interface of the machine that runs PlayVia, " +
              "so they are reachable only from that machine."
            : null;

        if (status != ServerLifecycleStatus.Running)
        {
            return Unassigned("Not assigned: the server is not running.", note);
        }

        if (container.Availability != MonitoringAvailability.Available || container.Observation is not { } observation)
        {
            return Unassigned(
                container.Availability == MonitoringAvailability.NotSupported
                    ? "Not available: this hosting mode does not report connection details yet."
                    : "Not available right now: " + (container.Message ?? "the runtime could not be inspected."),
                note);
        }

        var services = observation.Services.Where(service => service.IsRunning).ToArray();
        var service = readiness.Service is { } main
            ? services.FirstOrDefault(item => item.Service == main)
            : services.FirstOrDefault(item => item.Endpoints.Count > 0);
        var endpoint = service?.Endpoints.FirstOrDefault(item => readiness.Port is null || item.ContainerPort == readiness.Port);
        return endpoint is null
            ? Unassigned("Not assigned: the server publishes no game port.", note)
            : new ServerConnectionDto(endpoint.Host, endpoint.Port, $"{endpoint.Host}:{endpoint.Port}", null, note);
    }

    private static ServerConnectionDto Unassigned(string reason, string? note) => new(null, null, null, reason, note);
}
