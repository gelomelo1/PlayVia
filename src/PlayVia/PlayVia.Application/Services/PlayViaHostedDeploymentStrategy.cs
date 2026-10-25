using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// PlayVia-hosted servers will run on PlayVia-managed provider infrastructure;
// allocation and isolation are not implemented yet.
public sealed class PlayViaHostedDeploymentStrategy : UnsupportedDeploymentStrategy
{
    public override HostingMode HostingMode => HostingMode.PlayViaHosted;

    public override string UnavailableReason =>
        "PlayVia Hosted servers are not available yet.";
}
