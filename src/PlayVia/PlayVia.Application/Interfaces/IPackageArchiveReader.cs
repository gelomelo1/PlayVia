using PlayVia.Application.Dtos.VersionUploads;

namespace PlayVia.Application.Interfaces;

public interface IPackageArchiveReader
{
    // Pass 1: validates archive metadata, paths and limits without extracting.
    // The archive stream is caller-owned: it is rewound before reading and left open.
    Task<ArchiveInspection> InspectAsync(
        Stream archive,
        PackageLimits limits,
        CancellationToken cancellationToken);

    // Pass 2: streams every inspected file into the target workspace while
    // counting the bytes actually expanded against the limits.
    Task<ArchiveExtraction> ExtractAsync(
        Stream archive,
        ArchiveInspection inspection,
        PackageLimits limits,
        IWorkspaceDirectory target,
        CancellationToken cancellationToken);
}
