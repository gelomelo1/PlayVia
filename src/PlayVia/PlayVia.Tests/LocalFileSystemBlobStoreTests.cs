using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;
using PlayVia.Infrastructure.Storage;

namespace PlayVia.Tests;

public sealed class LocalFileSystemBlobStoreTests : IAsyncLifetime
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "playvia-blobs-" + Guid.NewGuid().ToString("N"));
    private LocalFileSystemBlobStore store = null!;

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(root);
        store = new LocalFileSystemBlobStore(
            Options.Create(new LocalStorageOptions
            {
                ArtifactStorageDirectory = Path.Combine(root, "artifacts")
            }),
            NullLogger<LocalFileSystemBlobStore>.Instance);
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        Directory.Delete(root, recursive: true);
        return Task.CompletedTask;
    }

    private string Artifacts => Path.Combine(root, "artifacts");

    private string[] Blobs() =>
        Directory.Exists(Path.Combine(Artifacts, "sha256"))
            ? Directory.GetFiles(Path.Combine(Artifacts, "sha256"), "*", SearchOption.AllDirectories)
            : [];

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private async Task<(PlayVia.Application.Dtos.VersionUploads.BlobPublication Publication, string Sha)> PublishAsync(
        Guid operationId,
        string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        var sha = Sha(bytes);
        using var stream = new MemoryStream(bytes);
        var staged = await store.StageAsync(operationId, stream, sha, bytes.Length, default);
        return (await store.PublishAsync(operationId, staged, default), sha);
    }

    private sealed class References(params string[] referenced) : IArtifactReferenceLookup
    {
        public Task<bool> IsReferencedAsync(string sha256, CancellationToken cancellationToken) =>
            Task.FromResult(referenced.Contains(sha256));
    }

    [Fact]
    public async Task StagesVerifiesAndAtomicallyPublishesUnderTheContentHash()
    {
        var operation = Guid.NewGuid();
        var (publication, sha) = await PublishAsync(operation, "hello world");

        Assert.True(publication.Created);
        Assert.Equal($"sha256/{sha[..2]}/{sha}", publication.Blob.StorageKey);
        Assert.Equal(Path.Combine(Artifacts, "sha256", sha[..2], sha), Assert.Single(Blobs()));
        Assert.Equal("b94d27b9934d3e08a52e52d7da7dabfac484efe37a5380ee9088f7ace2efcde9", Sha("hello world"u8.ToArray()));
        await using var stream = await store.OpenReadAsync(publication.Blob.StorageKey, default);
        Assert.Equal("hello world", await new StreamReader(stream).ReadToEndAsync());
        Assert.True(await store.VerifyIntegrityAsync(sha, default));
    }

    [Fact]
    public async Task IdenticalContentReusesTheSameBlobAcrossOperations()
    {
        var (first, sha) = await PublishAsync(Guid.NewGuid(), "same bytes");
        var (second, _) = await PublishAsync(Guid.NewGuid(), "same bytes");
        var (other, otherSha) = await PublishAsync(Guid.NewGuid(), "different bytes");

        Assert.True(first.Created);
        Assert.False(second.Created);
        Assert.Equal(first.Blob.StorageKey, second.Blob.StorageKey);
        Assert.NotEqual(sha, otherSha);
        Assert.Equal(2, Blobs().Length);
        Assert.True(other.Created);
    }

    [Fact]
    public async Task StagingRejectsContentThatDoesNotMatchTheExpectedHashOrSize()
    {
        var operation = Guid.NewGuid();
        var bytes = "payload"u8.ToArray();

        using var wrongHash = new MemoryStream(bytes);
        await Assert.ThrowsAsync<InvalidDataException>(
            () => store.StageAsync(operation, wrongHash, Sha("other"u8.ToArray()), bytes.Length, default));

        using var tooLarge = new MemoryStream(bytes);
        await Assert.ThrowsAsync<InvalidDataException>(
            () => store.StageAsync(operation, tooLarge, Sha(bytes), bytes.Length - 1, default));

        using var tooSmall = new MemoryStream(bytes);
        await Assert.ThrowsAsync<InvalidDataException>(
            () => store.StageAsync(operation, tooSmall, Sha(bytes), bytes.Length + 1, default));

        Assert.Empty(Blobs());
        Assert.Empty(Directory.GetFiles(Path.Combine(Artifacts, ".staging"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task PublishingNeverExposesPartialFilesAtABlobPath()
    {
        var operation = Guid.NewGuid();
        var bytes = "partial"u8.ToArray();
        using var stream = new MemoryStream(bytes);
        var staged = await store.StageAsync(operation, stream, Sha(bytes), bytes.Length, default);

        Assert.Empty(Blobs());
        Assert.Null(await store.FindAsync(Guid.NewGuid(), staged.Sha256, default));

        await store.PublishAsync(operation, staged, default);

        Assert.Single(Blobs());
    }

    [Fact]
    public async Task ConcurrentPublicationOfIdenticalContentIsSafe()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ =>
            Task.Run(() => PublishAsync(Guid.NewGuid(), new string('z', 200_000)))));

        Assert.Single(results, item => item.Publication.Created);
        Assert.Single(Blobs());
        Assert.True(await store.VerifyIntegrityAsync(results[0].Sha, default));
    }

    [Fact]
    public async Task DetectsCorruptionOfPublishedBlobs()
    {
        var (publication, sha) = await PublishAsync(Guid.NewGuid(), "important");
        var path = Blobs().Single();
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        await File.WriteAllTextAsync(path, "tampered");

        Assert.False(await store.VerifyIntegrityAsync(sha, default));
        var operation = Guid.NewGuid();
        var bytes = Encoding.UTF8.GetBytes("important");
        using var stream = new MemoryStream(bytes);
        var staged = await store.StageAsync(operation, stream, sha, bytes.Length, default);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.PublishAsync(operation, staged, default));
        Assert.True(publication.Created);
    }

    [Fact]
    public async Task FailedOperationRemovesOnlyUnreferencedBlobsItCreated()
    {
        var failing = Guid.NewGuid();
        var (kept, keptSha) = await PublishAsync(failing, "referenced elsewhere");
        var (_, removedSha) = await PublishAsync(failing, "only mine");

        await store.AbortOperationAsync(failing, new References(keptSha), default);

        Assert.Equal(kept.Blob.StorageKey, $"sha256/{keptSha[..2]}/{keptSha}");
        Assert.Single(Blobs());
        Assert.NotNull(await store.FindAsync(Guid.NewGuid(), keptSha, default));
        Assert.Null(await store.FindAsync(Guid.NewGuid(), removedSha, default));
    }

    [Fact]
    public async Task FailedOperationDoesNotDeleteBlobsReusedFromEarlierUploads()
    {
        var (_, sha) = await PublishAsync(Guid.NewGuid(), "existing content");
        var later = Guid.NewGuid();
        Assert.NotNull(await store.FindAsync(later, sha, default));

        await store.AbortOperationAsync(later, new References(), default);

        Assert.Single(Blobs());
    }

    [Fact]
    public async Task BlobClaimedByAConcurrentOperationSurvivesAnotherOperationsAbort()
    {
        var first = Guid.NewGuid();
        var (_, sha) = await PublishAsync(first, "shared by two uploads");
        var second = Guid.NewGuid();
        Assert.NotNull(await store.FindAsync(second, sha, default));

        await store.AbortOperationAsync(first, new References(), default);
        Assert.Single(Blobs());

        await store.CompleteOperationAsync(second, default);
        Assert.Single(Blobs());
    }

    [Fact]
    public async Task CompletingAnOperationKeepsBlobsAndDiscardsStaging()
    {
        var operation = Guid.NewGuid();
        await PublishAsync(operation, "kept");
        var bytes = "unpublished"u8.ToArray();
        using var stream = new MemoryStream(bytes);
        await store.StageAsync(operation, stream, Sha(bytes), bytes.Length, default);

        await store.CompleteOperationAsync(operation, default);

        Assert.Single(Blobs());
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(Artifacts, ".staging")));
    }

    [Fact]
    public async Task CleanupAndAbortAreIdempotent()
    {
        var operation = Guid.NewGuid();
        await PublishAsync(operation, "temporary");

        await store.AbortOperationAsync(operation, new References(), default);
        await store.AbortOperationAsync(operation, new References(), default);
        await store.CompleteOperationAsync(operation, default);
        await store.CleanupAbandonedAsync(TimeSpan.Zero, new References(), default);
        await store.CleanupAbandonedAsync(TimeSpan.Zero, new References(), default);

        Assert.Empty(Blobs());
    }

    [Fact]
    public async Task AbandonedCleanupRemovesStaleStagingAndUnreferencedBlobsOnly()
    {
        var crashed = Guid.NewGuid();
        var (_, referencedSha) = await PublishAsync(Guid.NewGuid(), "referenced");
        var (_, orphanSha) = await PublishAsync(crashed, "orphan after crash");
        var bytes = "half done"u8.ToArray();
        using var stream = new MemoryStream(bytes);
        await store.StageAsync(crashed, stream, Sha(bytes), bytes.Length, default);

        // Simulate a restart: the new process knows nothing about the old operations.
        var restarted = new LocalFileSystemBlobStore(
            Options.Create(new LocalStorageOptions { ArtifactStorageDirectory = Artifacts }),
            NullLogger<LocalFileSystemBlobStore>.Instance);

        await restarted.CleanupAbandonedAsync(TimeSpan.FromHours(1), new References(referencedSha), default);
        Assert.Equal(2, Blobs().Length);

        await restarted.CleanupAbandonedAsync(TimeSpan.Zero, new References(referencedSha), default);

        Assert.Equal(Path.Combine(Artifacts, "sha256", referencedSha[..2], referencedSha), Assert.Single(Blobs()));
        Assert.Null(await restarted.FindAsync(Guid.NewGuid(), orphanSha, default));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(Artifacts, ".staging")));
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("sha256/zz/not-a-hash")]
    [InlineData("sha256/ab/../../x")]
    public async Task RejectsMalformedStorageKeys(string key)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => store.OpenReadAsync(key, default));
    }

    [Fact]
    public async Task ContentHasherMatchesKnownDigests()
    {
        using var stream = new MemoryStream("abc"u8.ToArray());

        Assert.Equal(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            await ContentHasher.Sha256HexAsync(stream, default));
        Assert.True(ContentHasher.IsValidSha256(new string('a', 64)));
        Assert.False(ContentHasher.IsValidSha256(new string('A', 64)));
    }

    [Fact]
    public void StorageOptionsRequireSeparateAbsoluteDirectories()
    {
        Assert.Throws<InvalidOperationException>(() => new LocalStorageOptions().ResolveArtifactStorageDirectory());
        Assert.Throws<InvalidOperationException>(() =>
            new LocalStorageOptions { ArtifactStorageDirectory = "relative/path" }.ResolveArtifactStorageDirectory());

        var nested = new LocalStorageOptions
        {
            ArtifactStorageDirectory = Path.Combine(root, "a"),
            WorkspaceDirectory = Path.Combine(root, "a", "workspaces")
        };
        Assert.Throws<InvalidOperationException>(nested.ResolveWorkspaceDirectory);
        Assert.Throws<InvalidOperationException>(() =>
            new LocalStorageOptions { UploadSourceDirectory = Path.Combine(root, "missing") }.ResolveUploadSourceDirectory());
    }
}
