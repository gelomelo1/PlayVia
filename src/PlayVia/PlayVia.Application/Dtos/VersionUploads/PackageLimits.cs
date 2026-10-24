namespace PlayVia.Application.Dtos.VersionUploads;

// Centralized, configurable resource limits. Defaults follow the documented
// baseline in docs/business-logic.md.
public sealed class PackageLimits
{
    public const long MiB = 1024 * 1024;

    public long MaxManifestBytes { get; set; } = 1 * MiB;
    public long MaxArchiveBytes { get; set; } = 25 * MiB;
    public long MaxFileBytes { get; set; } = 10 * MiB;
    public long MaxTotalUncompressedBytes { get; set; } = 25 * MiB;
    public long MaxDefinitionLogicalBytes { get; set; } = 100 * MiB;
    public int MaxEntryCount { get; set; } = 1000;
    public int MaxDirectoryDepth { get; set; } = 16;
    public double MaxCompressionRatio { get; set; } = 100;
    public long CompressionRatioMinBytes { get; set; } = 64 * 1024;
    public int MaxManifestFields { get; set; } = 200;
    public int MaxTokenValueLength { get; set; } = 4096;

    public void Validate()
    {
        if (MaxManifestBytes <= 0 || MaxArchiveBytes <= 0 || MaxFileBytes <= 0 ||
            MaxTotalUncompressedBytes <= 0 || MaxDefinitionLogicalBytes <= 0 ||
            MaxEntryCount <= 0 || MaxDirectoryDepth <= 0 ||
            MaxCompressionRatio <= 1 || CompressionRatioMinBytes < 0 ||
            MaxManifestFields <= 0 || MaxTokenValueLength <= 0)
        {
            throw new InvalidOperationException(
                "VersionUpload:Limits contains a non-positive limit.");
        }
    }
}

public sealed class SmokeTestPolicy
{
    public TimeSpan DefaultReadinessTimeout { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan MaxReadinessTimeout { get; set; } = TimeSpan.FromMinutes(15);

    public void Validate()
    {
        if (DefaultReadinessTimeout <= TimeSpan.Zero ||
            MaxReadinessTimeout < DefaultReadinessTimeout)
        {
            throw new InvalidOperationException(
                "VersionUpload:SmokeTest timeouts are invalid.");
        }
    }
}
