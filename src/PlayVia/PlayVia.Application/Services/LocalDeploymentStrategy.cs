using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// Local targets will be managed through the PlayVia agent, which does not exist yet.
public sealed class LocalDeploymentStrategy : UnsupportedDeploymentStrategy
{
    public override HostingMode HostingMode => HostingMode.Local;

    public override string UnavailableReason =>
        "Local hosting is not available yet: it requires the PlayVia agent.";
}
