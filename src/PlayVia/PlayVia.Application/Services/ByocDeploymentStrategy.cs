using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services;

// BYOC will provision through an IHostingProvider integration for the user's
// connected cloud account; no provider integration exists yet.
public sealed class ByocDeploymentStrategy : UnsupportedDeploymentStrategy
{
    public override HostingMode HostingMode => HostingMode.Byoc;

    public override string UnavailableReason =>
        "Bring Your Own Cloud hosting is not available yet.";
}
