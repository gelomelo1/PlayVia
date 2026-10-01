namespace PlayVia.Domain.Enums;

public enum ServerRuntimeState
{
    Unknown = 0,
    Provisioning = 1,
    Stopped = 2,
    Starting = 3,
    Running = 4,
    Stopping = 5,
    Failed = 6,
    Deleting = 7,
    Deleted = 8
}
