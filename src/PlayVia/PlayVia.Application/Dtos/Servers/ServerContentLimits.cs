using PlayVia.Application.Dtos.VersionUploads;

namespace PlayVia.Application.Dtos.Servers;

// Limits of mod and world uploads, bound from the "ServerContent" section.
// They reuse PackageLimits, so the same safe ZIP reader enforces them.
public sealed class ServerContentLimits
{
    public const string SectionName = "ServerContent";

    // Hard caps of the HTTP request bodies; configured limits must stay below.
    public const long MaxModRequestBytes = 128 * PackageLimits.MiB;
    public const long MaxWorldRequestBytes = 512 * PackageLimits.MiB;

    public PackageLimits Mods { get; set; } = new()
    {
        MaxArchiveBytes = 64 * PackageLimits.MiB,
        MaxFileBytes = 64 * PackageLimits.MiB,
        MaxTotalUncompressedBytes = 128 * PackageLimits.MiB,
        MaxEntryCount = 200,
        MaxDirectoryDepth = 2
    };

    public PackageLimits Worlds { get; set; } = new()
    {
        MaxArchiveBytes = 256 * PackageLimits.MiB,
        MaxFileBytes = 256 * PackageLimits.MiB,
        MaxTotalUncompressedBytes = 1024 * PackageLimits.MiB,
        MaxEntryCount = 20000,
        MaxDirectoryDepth = 12
    };

    public void Validate()
    {
        Mods.Validate();
        Worlds.Validate();
        if (Mods.MaxArchiveBytes > MaxModRequestBytes || Worlds.MaxArchiveBytes > MaxWorldRequestBytes)
        {
            throw new InvalidOperationException("ServerContent archive limits exceed the request size caps.");
        }
    }
}
