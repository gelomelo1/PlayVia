namespace PlayVia.Domain.Enums;

public enum ServerOperationType
{
    Create = 0,
    Start = 1,
    Stop = 2,
    Restart = 3,
    UpdateConfiguration = 4,
    Delete = 5,
    // Upload, activate or deactivate mods of a compatible runtime.
    ManageMods = 6,
    // Upload or activate a world/map of a compatible runtime.
    ManageWorlds = 7
}
