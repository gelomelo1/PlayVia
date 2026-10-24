using System.Text;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Infrastructure.Archives;

namespace PlayVia.Tests;

public sealed class ZipPackageArchiveReaderTests
{
    private static readonly ZipPackageArchiveReader Reader = new();

    private static byte[] Text(string value) => Encoding.UTF8.GetBytes(value);

    private static Task<ArchiveInspection> Inspect(
        MemoryStream archive,
        PackageLimits? limits = null) =>
        Reader.InspectAsync(archive, limits ?? new PackageLimits(), default);

    [Fact]
    public async Task InspectsNestedFoldersAndNormalizesPaths()
    {
        using var archive = ZipBuilder.Create(
            ("docker-compose.yml", Text("services: {}")),
            ("config\\server.properties", Text("a=1")),
            ("data/maps/world/level.dat", Text("x")),
            ("data/empty-dir/", []));

        var inspection = await Inspect(archive);

        Assert.True(inspection.IsValid);
        Assert.Equal(
            ["config/server.properties", "data/maps/world/level.dat", "docker-compose.yml"],
            inspection.Files.Select(file => file.Path).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("a/../../evil.txt")]
    [InlineData("a/./b.txt")]
    [InlineData("..\\evil.txt")]
    [InlineData("/etc/passwd")]
    [InlineData("\\windows\\system32\\x")]
    [InlineData("C:\\temp\\x.txt")]
    [InlineData("C:/temp/x.txt")]
    [InlineData("a//b.txt")]
    [InlineData("bad\u0001name.txt")]
    [InlineData("trailing-dot.")]
    [InlineData("nul\0byte.txt")]
    public async Task RejectsUnsafeEntryNames(string name)
    {
        using var archive = ZipBuilder.Create((name, Text("x")));

        var inspection = await Inspect(archive);

        Assert.Contains(inspection.Issues, issue => issue.Code == "archive_invalid_path");
        Assert.Empty(inspection.Files);
    }

    [Fact]
    public async Task RejectsDuplicateNormalizedPaths()
    {
        using var archive = ZipBuilder.Create(("a/b.txt", Text("1")), ("a\\b.txt", Text("2")));

        Assert.Contains((await Inspect(archive)).Issues, issue => issue.Code == "archive_duplicate_path");
    }

    [Fact]
    public async Task RejectsExactDuplicateEntries()
    {
        using var archive = ZipBuilder.Create(("a.txt", Text("1")), ("a.txt", Text("2")));

        Assert.Contains((await Inspect(archive)).Issues, issue => issue.Code == "archive_duplicate_path");
    }

    [Fact]
    public async Task RejectsCaseAndUnicodeNormalizationCollisions()
    {
        using var caseArchive = ZipBuilder.Create(("Config.yml", Text("1")), ("config.yml", Text("2")));
        using var unicodeArchive = ZipBuilder.Create(("caf\u00e9.txt", Text("1")), ("cafe\u0301.txt", Text("2")));

        Assert.Contains((await Inspect(caseArchive)).Issues, issue => issue.Code == "archive_path_collision");
        Assert.Contains((await Inspect(unicodeArchive)).Issues, issue => issue.Code is "archive_path_collision" or "archive_duplicate_path");
    }

    [Fact]
    public async Task RejectsPathsThatAreBothFileAndDirectory()
    {
        using var archive = ZipBuilder.Create(("data", Text("file")), ("data/inner.txt", Text("x")));

        Assert.Contains((await Inspect(archive)).Issues, issue => issue.Code == "archive_path_conflict");
    }

    [Fact]
    public async Task RejectsSymbolicLinksAndSpecialFiles()
    {
        using var symlink = ZipBuilder.Create(("link", Text("/etc/passwd"), 0xA1FF << 16));
        using var fifo = ZipBuilder.Create(("pipe", [], 0x11A4 << 16));
        using var reparse = ZipBuilder.Create(("junction", [], 0x400));

        foreach (var archive in new[] { symlink, fifo, reparse })
        {
            var inspection = await Inspect(archive);
            Assert.Contains(inspection.Issues, issue => issue.Code == "archive_unsupported_entry");
            Assert.Empty(inspection.Files);
        }
    }

    [Fact]
    public async Task AcceptsRegularFilesWithUnixAttributes()
    {
        using var archive = ZipBuilder.Create(("run.sh", Text("#!/bin/sh"), 0x81ED << 16));

        Assert.True((await Inspect(archive)).IsValid);
    }

    [Fact]
    public async Task RejectsMalformedArchives()
    {
        using var garbage = new MemoryStream(Encoding.ASCII.GetBytes("this is definitely not a zip file"));
        using var truncated = ZipBuilder.Create(("a.txt", Text(new string('x', 1000))));
        truncated.SetLength(truncated.Length - 30);

        Assert.Contains((await Inspect(garbage)).Issues, issue => issue.Code == "archive_malformed");
        Assert.Contains((await Inspect(truncated)).Issues, issue => issue.Code == "archive_malformed");
    }

    [Fact]
    public async Task EnforcesEntryCountDepthAndFileLimits()
    {
        var limits = new PackageLimits
        {
            MaxEntryCount = 3,
            MaxDirectoryDepth = 3,
            MaxFileBytes = 10,
            MaxTotalUncompressedBytes = 15
        };

        using var tooMany = ZipBuilder.Create(("a", Text("1")), ("b", Text("1")), ("c", Text("1")), ("d", Text("1")));
        using var tooDeep = ZipBuilder.Create(("a/b/c/d.txt", Text("1")));
        using var tooLarge = ZipBuilder.Create(("big.bin", Text(new string('x', 11))));
        using var tooBigTotal = ZipBuilder.Create(("a", Text(new string('x', 8))), ("b", Text(new string('y', 8))));

        Assert.Contains((await Inspect(tooMany, limits)).Issues, issue => issue.Code == "archive_too_many_entries");
        Assert.Contains((await Inspect(tooDeep, limits)).Issues, issue => issue.Code == "archive_too_deep");
        Assert.Contains((await Inspect(tooLarge, limits)).Issues, issue => issue.Code == "file_too_large");
        Assert.Contains((await Inspect(tooBigTotal, limits)).Issues, issue => issue.Code == "package_too_large");
    }

    [Fact]
    public async Task EnforcesCompressedArchiveSize()
    {
        using var archive = ZipBuilder.Create(("a.txt", Text("hello")));

        var inspection = await Inspect(archive, new PackageLimits { MaxArchiveBytes = 10 });

        Assert.Contains(inspection.Issues, issue => issue.Code == "archive_too_large");
    }

    [Fact]
    public async Task RejectsUnreasonableCompressionRatios()
    {
        using var archive = ZipBuilder.Create(("zeros.bin", new byte[4 * 1024 * 1024]));

        var inspection = await Inspect(archive, new PackageLimits { MaxFileBytes = 8 * 1024 * 1024 });

        Assert.Contains(inspection.Issues, issue => issue.Code == "archive_compression_ratio");
    }

    [Fact]
    public async Task ExtractionCountsActualBytesInsteadOfTrustingDeclaredSizes()
    {
        using var archive = ZipBuilder.Create(("a.txt", Text(new string('x', 5000))));
        var honest = await Inspect(archive);
        var lying = new ArchiveInspection(
            [new ArchiveEntryInfo("a.txt", 10, honest.Files[0].CompressedBytes)],
            10,
            []);

        await using var host = UploadPipelineHost.Create();
        var workspaces = (PlayVia.Application.Interfaces.IWorkspaceProvider)host.Services
            .GetService(typeof(PlayVia.Application.Interfaces.IWorkspaceProvider))!;
        await using var workspace = await workspaces.CreateAsync(Guid.NewGuid(), "extracted", default);

        var extraction = await Reader.ExtractAsync(archive, lying, new PackageLimits(), workspace, default);

        Assert.Contains(extraction.Issues, issue => issue.Code == "archive_expansion_exceeded");
        Assert.Empty(extraction.Files);
    }

    [Fact]
    public async Task ExtractsEveryFileIntoTheWorkspaceAndLeavesTheCallersStreamOpen()
    {
        using var archive = ZipBuilder.Create(
            ("docker-compose.yml", Text("services: {}")),
            ("config/a.txt", Text("alpha")));
        var inspection = await Inspect(archive);

        await using var host = UploadPipelineHost.Create();
        var workspaces = (PlayVia.Application.Interfaces.IWorkspaceProvider)host.Services
            .GetService(typeof(PlayVia.Application.Interfaces.IWorkspaceProvider))!;
        await using var workspace = await workspaces.CreateAsync(Guid.NewGuid(), "extracted", default);

        var extraction = await Reader.ExtractAsync(archive, inspection, new PackageLimits(), workspace, default);

        Assert.True(extraction.IsValid);
        Assert.Equal(2, extraction.Files.Count);
        await using (var stream = await workspace.OpenReadAsync("config/a.txt", default))
        {
            Assert.Equal("alpha", await new StreamReader(stream).ReadToEndAsync());
        }

        Assert.True(archive.CanRead);
        Assert.True(archive.CanSeek);
    }

    [Fact]
    public async Task WorkspaceRefusesPathsOutsideItsRootAndRemovesEverythingOnDispose()
    {
        await using var host = UploadPipelineHost.Create();
        var workspaces = (PlayVia.Application.Interfaces.IWorkspaceProvider)host.Services
            .GetService(typeof(PlayVia.Application.Interfaces.IWorkspaceProvider))!;
        var workspace = await workspaces.CreateAsync(Guid.NewGuid(), "extracted", default);
        await using (var stream = await workspace.CreateAsync("a/b.txt", default))
        {
            await stream.WriteAsync("x"u8.ToArray());
        }

        await Assert.ThrowsAsync<ArgumentException>(() => workspace.CreateAsync("../escape.txt", default));
        await Assert.ThrowsAsync<ArgumentException>(() => workspace.OpenReadAsync("/etc/passwd", default));
        Assert.NotEmpty(Directory.EnumerateFileSystemEntries(host.WorkspaceDirectory));

        await workspace.DisposeAsync();
        await workspace.DisposeAsync();

        Assert.Empty(Directory.EnumerateFileSystemEntries(host.WorkspaceDirectory));
    }
}
