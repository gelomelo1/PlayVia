namespace PlayVia.Domain.Enums;

public enum ShutdownMode
{
    // The game receives a stop signal and may save before exiting.
    Graceful = 0,
    // The containers are killed; unsaved progress can be lost.
    Immediate = 1
}
