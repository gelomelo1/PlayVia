namespace PlayVia.Domain.Enums;

// Where and how a server is deployed. A hosting mode is not a cloud provider:
// Byoc and PlayViaHosted targets may use different HostingProvider records.
public enum HostingMode
{
    Local = 0,
    Byoc = 1,
    PlayViaHosted = 2,
    // Development/testing only: Docker on the machine that runs the backend.
    Test = 3
}
