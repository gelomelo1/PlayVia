using System.IO.Compression;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Validations;

namespace PlayVia.Infrastructure.Archives;

// ZIP implementation of IPackageArchiveReader.
//
// Stream ownership: the archive stream belongs to the caller. It is rewound
// before each pass and never disposed (ZipArchive is opened with leaveOpen).
// Nothing is extracted by InspectAsync; ExtractAsync streams entry by entry and
// counts the bytes actually expanded, never trusting declared sizes.
public sealed class ZipPackageArchiveReader : IPackageArchiveReader
{
    private const int CopyBufferSize = 81920;
    private const int UnixTypeMask = 0xF000;
    private const int UnixRegularFile = 0x8000;
    private const int UnixDirectory = 0x4000;
    private const int UnixSymlink = 0xA000;
    private const int WindowsReparsePoint = 0x400;

    public Task<ArchiveInspection> InspectAsync(
        Stream archive,
        PackageLimits limits,
        CancellationToken cancellationToken)
    {
        var issues = new List<UploadIssue>();

        if (archive.Length > limits.MaxArchiveBytes)
        {
            issues.Add(new UploadIssue(
                "archive_too_large",
                $"The package archive exceeds the {limits.MaxArchiveBytes} byte limit."));
            return Task.FromResult(new ArchiveInspection([], 0, issues));
        }

        if (!TryOpen(archive, out var zip, issues))
        {
            return Task.FromResult(new ArchiveInspection([], 0, issues));
        }

        using (zip)
        {
            if (zip.Entries.Count > limits.MaxEntryCount)
            {
                issues.Add(new UploadIssue(
                    "archive_too_many_entries",
                    $"The package archive has more than {limits.MaxEntryCount} entries."));
                return Task.FromResult(new ArchiveInspection([], 0, issues));
            }

            var files = new List<ArchiveEntryInfo>();
            var byPath = new Dictionary<string, string>(StringComparer.Ordinal);
            var byCollisionKey = new Dictionary<string, string>(StringComparer.Ordinal);
            long total = 0;

            foreach (var entry in zip.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var isDirectory = entry.FullName.EndsWith('/');
                var name = Printable(entry.FullName);

                if (!TryNormalizeEntryName(entry.FullName, out var path))
                {
                    issues.Add(new UploadIssue(
                        "archive_invalid_path",
                        $"The archive entry '{name}' has an invalid, absolute, ambiguous or path-traversing name."));
                    continue;
                }

                if (path.Split('/').Length > limits.MaxDirectoryDepth)
                {
                    issues.Add(new UploadIssue(
                        "archive_too_deep",
                        $"'{name}' is nested deeper than {limits.MaxDirectoryDepth} levels.",
                        Path: path));
                    continue;
                }

                var special = DescribeUnsupportedEntry(entry);
                if (special is not null)
                {
                    issues.Add(new UploadIssue(
                        "archive_unsupported_entry",
                        $"'{name}' is {special}, which is not supported.",
                        Path: path));
                    continue;
                }

                if (isDirectory)
                {
                    if (entry.Length != 0)
                    {
                        issues.Add(new UploadIssue(
                            "archive_unsupported_entry",
                            $"The directory entry '{name}' carries data.",
                            Path: path));
                    }

                    continue;
                }

                if (byPath.ContainsKey(path))
                {
                    issues.Add(new UploadIssue(
                        "archive_duplicate_path",
                        $"The path '{path}' occurs more than once in the archive.",
                        Path: path));
                    continue;
                }

                var key = PackagePathPolicy.CollisionKey(path);
                if (byCollisionKey.TryGetValue(key, out var other))
                {
                    issues.Add(new UploadIssue(
                        "archive_path_collision",
                        $"'{path}' and '{other}' differ only by letter case or Unicode normalization and would collide on some filesystems.",
                        Path: path));
                    continue;
                }

                byPath[path] = path;
                byCollisionKey[key] = path;

                if (entry.Length > limits.MaxFileBytes)
                {
                    issues.Add(new UploadIssue(
                        "file_too_large",
                        $"'{path}' exceeds the {limits.MaxFileBytes} byte per-file limit.",
                        Path: path));
                }

                if (ExceedsRatio(entry.Length, entry.CompressedLength, limits))
                {
                    issues.Add(new UploadIssue(
                        "archive_compression_ratio",
                        $"'{path}' has an unreasonable compression ratio.",
                        Path: path));
                }

                total += entry.Length;
                files.Add(new ArchiveEntryInfo(path, entry.Length, entry.CompressedLength));
            }

            if (total > limits.MaxTotalUncompressedBytes)
            {
                issues.Add(new UploadIssue(
                    "package_too_large",
                    $"The expanded package exceeds the {limits.MaxTotalUncompressedBytes} byte limit."));
            }

            if (ExceedsRatio(total, archive.Length, limits))
            {
                issues.Add(new UploadIssue(
                    "archive_compression_ratio",
                    "The archive's overall compression ratio is unreasonable."));
            }

            AddFileDirectoryConflicts(files, issues);
            return Task.FromResult(new ArchiveInspection(files, total, issues));
        }
    }

    public async Task<ArchiveExtraction> ExtractAsync(
        Stream archive,
        ArchiveInspection inspection,
        PackageLimits limits,
        IWorkspaceDirectory target,
        CancellationToken cancellationToken)
    {
        var issues = new List<UploadIssue>();
        if (!TryOpen(archive, out var zip, issues))
        {
            return new ArchiveExtraction([], issues);
        }

        using (zip)
        {
            var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            foreach (var entry in zip.Entries)
            {
                if (!entry.FullName.EndsWith('/') && TryNormalizeEntryName(entry.FullName, out var path))
                {
                    entries.TryAdd(path, entry);
                }
            }

            var extracted = new List<PackageFile>(inspection.Files.Count);
            long total = 0;
            foreach (var file in inspection.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!entries.TryGetValue(file.Path, out var entry))
                {
                    issues.Add(new UploadIssue(
                        "archive_changed",
                        $"'{file.Path}' disappeared from the archive between inspection and extraction.",
                        Path: file.Path));
                    break;
                }

                long written;
                try
                {
                    await using var source = entry.Open();
                    await using var destination = await target.CreateAsync(file.Path, cancellationToken);
                    var buffer = new byte[CopyBufferSize];
                    written = 0;
                    int read;
                    while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                    {
                        written += read;
                        total += read;
                        if (written > limits.MaxFileBytes ||
                            written > file.UncompressedBytes ||
                            total > limits.MaxTotalUncompressedBytes)
                        {
                            issues.Add(new UploadIssue(
                                "archive_expansion_exceeded",
                                $"'{file.Path}' expands beyond its declared size or the package limits.",
                                Path: file.Path));
                            return new ArchiveExtraction([], issues);
                        }

                        await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    }
                }
                catch (Exception exception) when (
                    exception is InvalidDataException or NotSupportedException or IOException)
                {
                    issues.Add(new UploadIssue(
                        "archive_entry_unreadable",
                        $"'{file.Path}' could not be read from the archive. It may be corrupt, encrypted or use an unsupported compression method.",
                        Path: file.Path));
                    return new ArchiveExtraction([], issues);
                }

                if (written != file.UncompressedBytes ||
                    ExceedsRatio(written, file.CompressedBytes, limits))
                {
                    issues.Add(new UploadIssue(
                        written != file.UncompressedBytes ? "archive_size_mismatch" : "archive_compression_ratio",
                        $"'{file.Path}' does not match its declared size or has an unreasonable compression ratio.",
                        Path: file.Path));
                    return new ArchiveExtraction([], issues);
                }

                extracted.Add(new PackageFile(file.Path, written));
            }

            return new ArchiveExtraction(issues.Count == 0 ? extracted : [], issues);
        }
    }

    private static bool TryOpen(Stream archive, out ZipArchive zip, List<UploadIssue> issues)
    {
        zip = null!;
        try
        {
            archive.Position = 0;
            zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
            _ = zip.Entries.Count;
            return true;
        }
        catch (Exception exception) when (
            exception is InvalidDataException or NotSupportedException or IOException)
        {
            zip?.Dispose();
            issues.Add(new UploadIssue(
                "archive_malformed",
                "The package is not a valid ZIP archive."));
            return false;
        }
    }

    private static bool TryNormalizeEntryName(string fullName, out string path) =>
        PackagePathPolicy.TryNormalize(fullName.TrimEnd('/'), out path);

    private static string? DescribeUnsupportedEntry(ZipArchiveEntry entry)
    {
        var attributes = entry.ExternalAttributes;
        if ((attributes & WindowsReparsePoint) != 0)
        {
            return "a reparse point or symbolic link";
        }

        var type = (attributes >> 16) & UnixTypeMask;
        return type switch
        {
            0 or UnixRegularFile or UnixDirectory => null,
            UnixSymlink => "a symbolic link",
            _ => "a special file"
        };
    }

    private static bool ExceedsRatio(long uncompressed, long compressed, PackageLimits limits) =>
        uncompressed >= limits.CompressionRatioMinBytes &&
        uncompressed > Math.Max(compressed, 1) * limits.MaxCompressionRatio;

    private static void AddFileDirectoryConflicts(
        IReadOnlyList<ArchiveEntryInfo> files,
        List<UploadIssue> issues)
    {
        var filePaths = files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var parts = file.Path.Split('/');
            for (var length = 1; length < parts.Length; length++)
            {
                var parent = string.Join('/', parts.Take(length));
                if (filePaths.Contains(parent))
                {
                    issues.Add(new UploadIssue(
                        "archive_path_conflict",
                        $"'{parent}' is both a file and a directory.",
                        Path: parent));
                    break;
                }
            }
        }
    }

    // Keeps untrusted names safe for messages.
    private static string Printable(string name)
    {
        var shortened = name.Length > 120 ? name[..120] + "..." : name;
        return new string(shortened.Select(character => char.IsControl(character) ? '?' : character).ToArray());
    }
}
