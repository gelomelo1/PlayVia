using PlayVia.Domain.Enums;

namespace PlayVia.Domain.Entities;

// Persisted verification result of one feature a version declares. Written by
// the upload pipeline together with the version and frozen with it.
public sealed class ServerDefinitionVersionFeature : Entity
{
    public Guid ServerDefinitionVersionId { get; set; }
    public Guid AdapterFeatureId { get; set; }

    public FeatureVerification Verification { get; set; }

    // Safe explanation of the verification result.
    public string Reason { get; set; } = string.Empty;

    public ServerDefinitionVersion ServerDefinitionVersion { get; set; } = null!;
    public AdapterFeature AdapterFeature { get; set; } = null!;
}
