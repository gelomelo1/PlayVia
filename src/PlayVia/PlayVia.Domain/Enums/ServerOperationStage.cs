namespace PlayVia.Domain.Enums;

// Ordered lifecycle-pipeline milestones shared by all server operation types;
// each type uses only the stages meaningful to it. Stable machine-readable
// codes are derived by the application layer, so values may be reordered only
// with a migration.
public enum ServerOperationStage
{
    Queued = 0,
    ValidatingRequest = 1,
    ResolvingVersion = 2,
    PreparingArtifacts = 3,
    ApplyingConfiguration = 4,
    CreatingContainer = 5,
    StartingServer = 6,
    StoppingServer = 7,
    RemovingResources = 8,
    VerifyingRuntime = 9,
    Completed = 10,
    Failed = 11,
    CreatingBackup = 12,
    WarningPlayers = 13,
    ApplyingFileChanges = 14
}
