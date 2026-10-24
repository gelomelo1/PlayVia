using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

// Writes the test-only rendered copy of a package (pipeline stage 6).
public sealed class PackageRenderer(
    IPlayViaTokenScanner scanner,
    IPlayViaTokenRenderer renderer) : IPackageRenderer
{
    public async Task<RenderResult> RenderAsync(
        IWorkspaceDirectory source,
        IWorkspaceDirectory target,
        IReadOnlyList<PackageFile> files,
        IReadOnlyList<PackageFileScan> scans,
        ResolvedManifest resolved,
        IReadOnlyDictionary<string, string> tokenValues,
        CancellationToken cancellationToken)
    {
        var issues = new List<UploadIssue>();
        var scansByPath = scans.ToDictionary(item => item.Path, StringComparer.Ordinal);
        var replaced = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var scan = scansByPath[file.Path].Scan;

            if (scan.Occurrences.Count == 0)
            {
                await using var input = await source.OpenReadAsync(file.Path, cancellationToken);
                await using var output = await target.CreateAsync(file.Path, cancellationToken);
                await input.CopyToAsync(output, cancellationToken);
                continue;
            }

            byte[] content;
            await using (var input = await source.OpenReadAsync(file.Path, cancellationToken))
            {
                using var buffer = new MemoryStream();
                await input.CopyToAsync(buffer, cancellationToken);
                content = buffer.ToArray();
            }

            var rendered = renderer.Render(content, scan, tokenValues);
            foreach (var (identifier, count) in rendered.ReplacementCounts)
            {
                replaced[identifier] = replaced.GetValueOrDefault(identifier) + count;
            }

            VerifyNoUnresolvedTokens(file.Path, rendered, issues);

            await using var destination = await target.CreateAsync(file.Path, cancellationToken);
            await destination.WriteAsync(rendered.Content, cancellationToken);
        }

        VerifyResolvedTokens(resolved, replaced, issues);
        return new RenderResult(issues);
    }

    private void VerifyNoUnresolvedTokens(
        string path,
        RenderedFile rendered,
        List<UploadIssue> issues)
    {
        var rescan = scanner.Scan(rendered.Content);

        bool IsProtected(int offset) => rendered.ProtectedRanges
            .Any(range => offset >= range.Start && offset < range.Start + range.Length);

        foreach (var occurrence in rescan.Occurrences.Where(item => !item.IsEscaped))
        {
            if (!IsProtected(occurrence.Offset))
            {
                issues.Add(new UploadIssue(
                    "token_unresolved",
                    $"An unresolved PlayVia token remained in the rendered '{path}'.",
                    Path: path,
                    TokenId: occurrence.Identifier));
            }
        }

        foreach (var malformed in rescan.Malformed.Where(item => !IsProtected(item.Offset)))
        {
            issues.Add(new UploadIssue(
                "token_unresolved",
                $"Malformed PlayVia token syntax remained in the rendered '{path}'.",
                Path: path));
        }
    }

    private static void VerifyResolvedTokens(
        ResolvedManifest resolved,
        Dictionary<string, int> replaced,
        List<UploadIssue> issues)
    {
        foreach (var field in resolved.Fields)
        {
            var expected = field.Files.Sum(file => file.Occurrences.Count);
            var actual = replaced.GetValueOrDefault($"playvia.{field.Id}");
            if (actual != expected)
            {
                issues.Add(new UploadIssue(
                    "token_unresolved",
                    $"The token for field '{field.Id}' was not replaced everywhere it occurs.",
                    TokenId: $"playvia.{field.Id}"));
            }
        }
    }
}
