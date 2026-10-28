namespace PlayVia.Domain.Enums;

// Ordered pipeline milestones. Stable machine-readable codes are derived by
// the application layer, so values may be reordered only with a migration.
public enum VersionUploadStage
{
    Received = 0,
    ValidatingRequest = 1,
    ValidatingManifest = 2,
    InspectingArchive = 3,
    ValidatingTokens = 4,
    PreparingSmokeTest = 5,
    StartingTestDeployment = 6,
    CheckingReadiness = 7,
    ProcessingArtifacts = 8,
    SavingVersion = 9,
    Completed = 10,
    Failed = 11,
    ValidatingFeatures = 12
}
