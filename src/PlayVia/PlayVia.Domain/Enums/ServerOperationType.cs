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
    ManageWorlds = 7,
    // Change the message of the day in the server's configuration file.
    UpdateMotd = 8,
    // Start or end maintenance mode: the main container with the server's
    // storage but without the game, for the terminal and the file manager.
    StartMaintenance = 9,
    StopMaintenance = 10
}
