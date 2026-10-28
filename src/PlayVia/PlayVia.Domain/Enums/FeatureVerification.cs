namespace PlayVia.Domain.Enums;

// Result of validating one feature that a server definition version declares,
// against the version's runtime, distribution, game version and package.
public enum FeatureVerification
{
    Verified = 0,
    Unsupported = 1
}
