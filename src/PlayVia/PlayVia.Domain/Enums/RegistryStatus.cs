namespace PlayVia.Domain.Enums;

// Availability of a registered adapter or adapter feature. Registration only
// describes what PlayVia knows about; it never implies that a particular
// server definition version supports it.
public enum RegistryStatus
{
    Available = 0,
    Disabled = 1,
    ComingSoon = 2
}
