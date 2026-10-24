using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Services;

namespace PlayVia.Infrastructure.Storage;

// Content-addressed blob store on the local filesystem:
//   <root>/sha256/<first two hex digits>/<sha256>      published, immutable blobs
//   <root>/.staging/<operation id>/<random>.part       in-flight, unpublished content
// Staging lives beside the blobs only so that publication is an atomic rename
// on the same filesystem; a partial file never appears at a blob path.
//
// Concurrency: an in-process claim registry plus a publication gate protect
// blobs that several operations want. Other processes are covered by the
// reference lookup and the age threshold of CleanupAbandonedAsync.
public sealed partial class LocalFileSystemBlobStore(
    IOptions<LocalStorageOptions> options,
    ILogger<LocalFileSystemBlobStore> logger) : IArtifactBlobStore
{
    private const string StagingFolder = ".staging";

    [GeneratedRegex("^sha256/[0-9a-f]{2}/[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex StorageKeyPattern();

    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<Guid, OperationState> operations = [];
    private readonly Dictionary<string, int> claimCounts = new(StringComparer.Ordinal);

    public async Task<BlobInfo?> FindAsync(
        Guid operationId,
        string sha256,
        CancellationToken cancellationToken)
    {
        RequireHash(sha256);
        await gate.WaitAsync(cancellationToken);
        try
        {
            var path = BlobPath(StorageKey(sha256));
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return null;
            }

            Claim(operationId, sha256);
            return new BlobInfo(sha256, StorageKey(sha256), file.Length);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<bool> VerifyIntegrityAsync(string sha256, CancellationToken cancellationToken)
    {
        RequireHash(sha256);
        var path = BlobPath(StorageKey(sha256));
        if (!File.Exists(path))
        {
            return false;
        }

        await using var stream = OpenRead(path);
        return string.Equals(
            await ContentHasher.Sha256HexAsync(stream, cancellationToken),
            sha256,
            StringComparison.Ordinal);
    }

    public async Task<StagedBlob> StageAsync(
        Guid operationId,
        Stream content,
        string expectedSha256,
        long expectedSize,
        CancellationToken cancellationToken)
    {
        RequireHash(expectedSha256);
        var stagingDirectory = StagingDirectory(operationId);
        Directory.CreateDirectory(stagingDirectory);
        var stagedPath = Path.Combine(stagingDirectory, Guid.NewGuid().ToString("N") + ".part");

        long copied = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            await using (var target = new FileStream(
                stagedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    copied += read;
                    if (copied > expectedSize)
                    {
                        throw new InvalidDataException("The content is larger than expected.");
                    }

                    hash.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }

            var actual = Convert.ToHexStringLower(hash.GetHashAndReset());
            if (copied != expectedSize || !string.Equals(actual, expectedSha256, StringComparison.Ordinal))
            {
                throw new InvalidDataException("The content does not match its expected SHA-256.");
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    stagedPath,
                    UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            }
        }
        catch
        {
            TryDelete(stagedPath);
            throw;
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            Claim(operationId, expectedSha256);
        }
        finally
        {
            gate.Release();
        }

        return new StagedBlob(expectedSha256, copied, Path.GetRelativePath(RootDirectory, stagedPath));
    }

    public async Task<BlobPublication> PublishAsync(
        Guid operationId,
        StagedBlob staged,
        CancellationToken cancellationToken)
    {
        RequireHash(staged.Sha256);
        var stagedPath = Path.GetFullPath(Path.Combine(RootDirectory, staged.StagingReference));
        var expectedPrefix = StagingDirectory(operationId) + Path.DirectorySeparatorChar;
        if (!stagedPath.StartsWith(expectedPrefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The staged content does not belong to this operation.");
        }

        var key = StorageKey(staged.Sha256);
        var destination = BlobPath(key);
        var info = new BlobInfo(staged.Sha256, key, staged.SizeBytes);

        await gate.WaitAsync(cancellationToken);
        try
        {
            Claim(operationId, staged.Sha256);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

            if (!File.Exists(destination))
            {
                try
                {
                    File.Move(stagedPath, destination, overwrite: false);
                    operations[operationId].Created.Add(staged.Sha256);
                    return new BlobPublication(info, true);
                }
                catch (IOException) when (File.Exists(destination))
                {
                    // Another process published the same content first.
                }
            }

            await EnsureExistingMatchesAsync(destination, staged, cancellationToken);
            TryDelete(stagedPath);
            return new BlobPublication(info, false);
        }
        finally
        {
            gate.Release();
        }
    }

    public Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        if (!StorageKeyPattern().IsMatch(storageKey))
        {
            throw new ArgumentException("The storage key is invalid.", nameof(storageKey));
        }

        return Task.FromResult<Stream>(OpenRead(BlobPath(storageKey)));
    }

    public async Task CompleteOperationAsync(Guid operationId, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            Release(operationId);
        }
        finally
        {
            gate.Release();
        }

        TryDeleteDirectory(StagingDirectory(operationId));
    }

    public async Task AbortOperationAsync(
        Guid operationId,
        IArtifactReferenceLookup references,
        CancellationToken cancellationToken)
    {
        TryDeleteDirectory(StagingDirectory(operationId));

        await gate.WaitAsync(cancellationToken);
        try
        {
            var created = operations.TryGetValue(operationId, out var state)
                ? state.Created.ToArray()
                : [];
            Release(operationId);

            foreach (var sha256 in created)
            {
                await DeleteIfUnreferencedAsync(sha256, references, cancellationToken);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task CleanupAbandonedAsync(
        TimeSpan minimumAge,
        IArtifactReferenceLookup references,
        CancellationToken cancellationToken)
    {
        var threshold = DateTime.UtcNow - minimumAge;
        var staging = Path.Combine(RootDirectory, StagingFolder);

        await gate.WaitAsync(cancellationToken);
        try
        {
            if (Directory.Exists(staging))
            {
                foreach (var directory in Directory.EnumerateDirectories(staging))
                {
                    var active = Guid.TryParseExact(Path.GetFileName(directory), "N", out var id) &&
                                 operations.ContainsKey(id);
                    if (!active && Directory.GetLastWriteTimeUtc(directory) <= threshold)
                    {
                        TryDeleteDirectory(directory);
                    }
                }
            }

            var blobRoot = Path.Combine(RootDirectory, "sha256");
            if (!Directory.Exists(blobRoot))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(blobRoot, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sha256 = Path.GetFileName(file);
                if (ContentHasher.IsValidSha256(sha256) &&
                    File.GetLastWriteTimeUtc(file) <= threshold)
                {
                    await DeleteIfUnreferencedAsync(sha256, references, cancellationToken);
                }
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private string RootDirectory => options.Value.ResolveArtifactStorageDirectory();

    private string StagingDirectory(Guid operationId) =>
        Path.Combine(RootDirectory, StagingFolder, operationId.ToString("N"));

    private static string StorageKey(string sha256) =>
        $"sha256/{sha256[..2]}/{sha256}";

    private string BlobPath(string storageKey) =>
        Path.Combine(RootDirectory, storageKey.Replace('/', Path.DirectorySeparatorChar));

    private static void RequireHash(string sha256)
    {
        if (!ContentHasher.IsValidSha256(sha256))
        {
            throw new ArgumentException("A lowercase hexadecimal SHA-256 is required.", nameof(sha256));
        }
    }

    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);

    // Callers hold the gate.
    private void Claim(Guid operationId, string sha256)
    {
        if (!operations.TryGetValue(operationId, out var state))
        {
            state = new OperationState();
            operations[operationId] = state;
        }

        if (state.Claims.Add(sha256))
        {
            claimCounts[sha256] = claimCounts.GetValueOrDefault(sha256) + 1;
        }
    }

    // Callers hold the gate.
    private void Release(Guid operationId)
    {
        if (!operations.Remove(operationId, out var state))
        {
            return;
        }

        foreach (var sha256 in state.Claims)
        {
            if (claimCounts.GetValueOrDefault(sha256) <= 1)
            {
                claimCounts.Remove(sha256);
            }
            else
            {
                claimCounts[sha256]--;
            }
        }
    }

    // Callers hold the gate.
    private async Task DeleteIfUnreferencedAsync(
        string sha256,
        IArtifactReferenceLookup references,
        CancellationToken cancellationToken)
    {
        if (claimCounts.GetValueOrDefault(sha256) > 0)
        {
            return;
        }

        if (await references.IsReferencedAsync(sha256, cancellationToken))
        {
            return;
        }

        var path = BlobPath(StorageKey(sha256));
        if (File.Exists(path))
        {
            logger.LogInformation("Removing unreferenced blob {Sha256}.", sha256);
            TryDelete(path);
        }
    }

    private static async Task EnsureExistingMatchesAsync(
        string existingPath,
        StagedBlob staged,
        CancellationToken cancellationToken)
    {
        var length = new FileInfo(existingPath).Length;
        if (length != staged.SizeBytes)
        {
            throw new InvalidDataException("Existing content with this hash has an unexpected size.");
        }

        await using var stream = OpenRead(existingPath);
        var actual = await ContentHasher.Sha256HexAsync(stream, cancellationToken);
        if (!string.Equals(actual, staged.Sha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Existing content with this hash is corrupt.");
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }

                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not delete '{Path}'.", path);
        }
    }

    private void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not delete directory '{Path}'.", path);
        }
    }

    private sealed class OperationState
    {
        public HashSet<string> Claims { get; } = new(StringComparer.Ordinal);
        public List<string> Created { get; } = [];
    }
}
