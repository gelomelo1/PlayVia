using PlayVia.Domain.Enums;

namespace PlayVia.Domain.Entities;

// A backup record of a server. Only the mock backup service exists: its records
// state that a backup was requested; no data was copied and nothing can be restored.
public sealed class ServerBackup : Entity
{
    public Guid ServerInstanceId { get; set; }
    public Guid? ServerOperationId { get; set; }

    public ServerBackupStatus Status { get; set; } = ServerBackupStatus.MockRecorded;

    // Safe description of the change that requested the backup.
    public string Reason { get; set; } = string.Empty;

    public bool IsMock { get; set; } = true;

    public ServerInstance ServerInstance { get; set; } = null!;
}
