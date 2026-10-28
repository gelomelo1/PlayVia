using System.Text.Json;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Validations;
using PlayVia.Domain.Enums;
using PlayVia.Domain.Validations;

namespace PlayVia.Application.Services;

// Orchestrates the ordered upload pipeline: validate, inspect, resolve file tokens,
// smoke-test a rendered copy, hash and stage content, then persist atomically.
// Cheap checks run before anything that spends CPU, disk or Docker resources.
//
// Consistency: files and database rows cannot share one transaction. Blobs are
// published first (immutable, content-addressed, so harmless when unreferenced)
// and the database transaction commits last. On failure the operation's staged
// files are discarded and its newly published blobs are removed only when no
// committed row or concurrent operation references them.
public sealed class VersionUploadPipeline(
    IUploadProgressReporter reporter,
    IVersionUploadRepository repository,
    IUserManifestParser manifestParser,
    IPackageArchiveReader archiveReader,
    IWorkspaceProvider workspaces,
    IPlayViaTokenScanner scanner,
    IPackageTokenResolver tokenResolver,
    IManifestValueResolver valueResolver,
    IPackageRenderer renderer,
    ISmokeTestRunner smokeTest,
    IArtifactBlobStore blobStore,
    IGameMonitorRegistry monitorRegistry,
    Adapters.AdapterConfigurationValidator adapterValidator,
    PackageLimits limits,
    SmokeTestPolicy smokePolicy,
    ILogger<VersionUploadPipeline> logger) : IVersionUploadPipeline
{
    private static readonly JsonSerializerOptions ResolvedManifestOptions =
        new(JsonSerializerDefaults.Web);

    public async Task<VersionUploadResult> UploadAsync(
        VersionUploadRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var run = new UploadRun
        {
            OperationId = await reporter.BeginAsync(
                new UploadOperationStart(
                    request.OwnerUserId,
                    request.ServerDefinitionId,
                    request.Version ?? string.Empty),
                cancellationToken)
        };

        try
        {
            var saved = await ExecuteAsync(request, run, cancellationToken);
            await FinishSuccessfullyAsync(run, saved);
            return new VersionUploadResult(
                run.OperationId,
                true,
                VersionUploadStage.Completed,
                saved.ServerDefinitionId,
                saved.ServerDefinitionVersionId,
                run.FileCount,
                run.TotalBytes,
                null,
                null,
                []);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await FinishFailedAsync(
                run,
                "upload_cancelled",
                "The upload was cancelled.",
                [],
                cancelled: true);
            throw;
        }
        catch (VersionUploadException exception)
        {
            await FinishFailedAsync(run, exception.ErrorCode, exception.Message, exception.Issues, false);
            return FailureResult(run, exception.ErrorCode, exception.Message, exception.Issues);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Version upload {OperationId} failed unexpectedly at {Stage}.", run.OperationId, run.Stage);
            const string message = "The upload failed because of an internal error.";
            await FinishFailedAsync(run, "upload_internal_error", message, [], false);
            return FailureResult(run, "upload_internal_error", message, []);
        }
    }

    private async Task<SavedVersion> ExecuteAsync(
        VersionUploadRequest request,
        UploadRun run,
        CancellationToken cancellationToken)
    {
        // Stage 1 - request and target.
        await EnterAsync(run, VersionUploadStage.ValidatingRequest, cancellationToken);
        Require(
            "request_invalid",
            "The upload request is invalid.",
            VersionUploadRequestValidator.Validate(request, limits, smokePolicy));

        var target = await repository.ResolveTargetAsync(
            request.OwnerUserId,
            request.ServerDefinitionId,
            request.NewServerDefinition,
            request.Version,
            cancellationToken);
        Require("target_invalid", "The upload target is not valid.", target.Issues);
        var existingBytes = target.Target!.ExistingLogicalBytes;

        var monitoring = monitorRegistry.Parse(request.MonitoringConfigurationJson);
        Require(
            "monitoring_configuration_invalid",
            "The monitoring configuration is invalid.",
            monitoring.Issues.Select(issue => new UploadIssue(issue.Code, issue.Message, Property: issue.Property)).ToArray());

        // Stage 2 - manifest.
        await EnterAsync(run, VersionUploadStage.ValidatingManifest, cancellationToken);
        var parsed = manifestParser.Parse(request.UserManifestJson);
        Require("manifest_invalid", "The user manifest is invalid.", parsed.Issues);
        var manifest = parsed.Manifest!;

        // Stage 3 - archive metadata, quota and bounded extraction.
        await EnterAsync(run, VersionUploadStage.InspectingArchive, cancellationToken);
        var inspection = await archiveReader.InspectAsync(request.Archive, limits, cancellationToken);
        Require("archive_invalid", "The package archive is invalid.", inspection.Issues);
        if (existingBytes + inspection.TotalUncompressedBytes > limits.MaxDefinitionLogicalBytes)
        {
            Require("definition_quota_exceeded", "The server definition's storage quota would be exceeded.",
            [
                new UploadIssue(
                    "definition_quota_exceeded",
                    $"This server definition may hold at most {limits.MaxDefinitionLogicalBytes} bytes across its versions.")
            ]);
        }

        run.Extracted = await workspaces.CreateAsync(
            run.OperationId, PackageConventions.ExtractedPurpose, cancellationToken);
        var extraction = await archiveReader.ExtractAsync(
            request.Archive, inspection, limits, run.Extracted, cancellationToken);
        Require("archive_invalid", "The package archive is invalid.", extraction.Issues);
        run.FileCount = extraction.Files.Count;
        run.TotalBytes = extraction.Files.Sum(file => file.SizeBytes);

        // Stages 4-5 - tokens and resolved manifest.
        await EnterAsync(run, VersionUploadStage.ValidatingTokens, cancellationToken);
        var scans = new List<PackageFileScan>(extraction.Files.Count);
        foreach (var file in extraction.Files)
        {
            await using var stream = await run.Extracted.OpenReadAsync(file.Path, cancellationToken);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken);
            scans.Add(new PackageFileScan(file.Path, scanner.Scan(buffer.GetBuffer().AsSpan(0, (int)buffer.Length))));
        }

        var resolution = tokenResolver.Resolve(manifest, extraction.Files, scans);
        Require("tokens_invalid", "The package contains invalid PlayVia file tokens.", resolution.Issues);
        var resolved = resolution.Manifest!;

        // Stage 5b - adapter and declared features against the package's Compose source.
        await EnterAsync(run, VersionUploadStage.ValidatingFeatures, cancellationToken);
        string composeSource;
        await using (var compose = await run.Extracted.OpenReadAsync(PackageConventions.ComposeFileName, cancellationToken))
        using (var reader = new StreamReader(compose))
        {
            composeSource = await reader.ReadToEndAsync(cancellationToken);
        }

        var (adapter, adapterIssues) = await adapterValidator.ValidateAsync(
            request.AdapterConfigurationJson,
            target.Target.GameKey ?? string.Empty,
            composeSource,
            monitoring.Configuration,
            cancellationToken);
        Require("adapter_configuration_invalid", "The adapter configuration or a declared feature is invalid.", adapterIssues);

        // Stage 6 - rendered test copy.
        await EnterAsync(run, VersionUploadStage.PreparingSmokeTest, cancellationToken);
        var values = valueResolver.Resolve(manifest, request.SmokeTest.Values);
        Require("smoke_test_configuration_invalid", "The smoke-test configuration is invalid.", values.Issues);

        run.Rendered = await workspaces.CreateAsync(
            run.OperationId, PackageConventions.RenderedPurpose, cancellationToken);
        var rendering = await renderer.RenderAsync(
            run.Extracted,
            run.Rendered,
            extraction.Files,
            scans,
            resolved,
            values.TokenValues,
            cancellationToken);
        Require("render_failed", "The smoke-test copy could not be rendered.", rendering.Issues);

        // Stage 7 - container smoke test (reports its own milestones).
        await smokeTest.RunAsync(
            run.OperationId,
            run.Rendered,
            request.SmokeTest.Probe,
            (stage, token) => EnterAsync(run, stage, token),
            cancellationToken);
        await DisposeWorkspaceAsync(run.Rendered);
        run.Rendered = null;

        // Stage 8 - hashes, reuse and blob publication.
        await EnterAsync(run, VersionUploadStage.ProcessingArtifacts, cancellationToken);
        var (hashed, blobs) = await ProcessArtifactsAsync(run, extraction.Files, cancellationToken);

        // Stage 9 - one atomic database transaction.
        await EnterAsync(run, VersionUploadStage.SavingVersion, cancellationToken);
        var saved = await repository.SaveVersionAsync(
            new SaveVersionCommand(
                request.OwnerUserId,
                request.ServerDefinitionId,
                request.NewServerDefinition,
                request.Version,
                request.ChangeNotes,
                GameVersionTagPolicy.NormalizeTags(request.Tags),
                request.PublishOnSuccess,
                request.UserManifestJson,
                JsonSerializer.Serialize(resolved, ResolvedManifestOptions),
                manifest.SchemaVersion,
                hashed,
                blobs,
                monitoring.Configuration is { } configuration
                    ? GameMonitorRegistry.Serialize(configuration)
                    : null,
                adapter),
            cancellationToken);
        return saved;
    }

    private async Task<(IReadOnlyList<HashedPackageFile>, IReadOnlyDictionary<string, BlobInfo>)>
        ProcessArtifactsAsync(
            UploadRun run,
            IReadOnlyList<PackageFile> files,
            CancellationToken cancellationToken)
    {
        var hashed = new List<HashedPackageFile>(files.Count);
        foreach (var file in files)
        {
            await using var stream = await run.Extracted!.OpenReadAsync(file.Path, cancellationToken);
            var sha256 = await ContentHasher.Sha256HexAsync(stream, cancellationToken);
            hashed.Add(new HashedPackageFile(file.Path, file.SizeBytes, sha256));
        }

        var uniqueByHash = hashed
            .GroupBy(item => item.Sha256, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var knownArtifacts = await repository.GetArtifactsByHashAsync(
            uniqueByHash.Keys.ToArray(), cancellationToken);

        var blobs = new Dictionary<string, BlobInfo>(StringComparer.Ordinal);
        foreach (var (sha256, sample) in uniqueByHash)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var existing = await blobStore.FindAsync(run.OperationId, sha256, cancellationToken);
            if (existing is not null)
            {
                var consistent = existing.SizeBytes == sample.SizeBytes &&
                    (!knownArtifacts.TryGetValue(sha256, out var known) ||
                     known.StorageKey == existing.StorageKey && known.SizeBytes == existing.SizeBytes) &&
                    await blobStore.VerifyIntegrityAsync(sha256, cancellationToken);
                if (!consistent)
                {
                    throw new VersionUploadException(
                        "blob_integrity_failed",
                        "Stored content failed its integrity check. Please contact an administrator.");
                }

                blobs[sha256] = existing;
                continue;
            }

            await using var stream = await run.Extracted!.OpenReadAsync(sample.Path, cancellationToken);
            var staged = await blobStore.StageAsync(
                run.OperationId, stream, sha256, sample.SizeBytes, cancellationToken);
            blobs[sha256] = (await blobStore.PublishAsync(run.OperationId, staged, cancellationToken)).Blob;
        }

        return (hashed, blobs);
    }

    private async Task EnterAsync(
        UploadRun run,
        VersionUploadStage stage,
        CancellationToken cancellationToken)
    {
        run.Stage = stage;
        await reporter.ReportStageAsync(run.OperationId, stage, cancellationToken);
    }

    private static void Require(
        string errorCode,
        string headline,
        IReadOnlyList<UploadIssue> issues)
    {
        if (issues.Count == 0)
        {
            return;
        }

        var message = issues.Count == 1
            ? issues[0].Message
            : $"{headline} {issues.Count} problems were found.";
        throw new VersionUploadException(errorCode, message, issues);
    }

    private async Task FinishSuccessfullyAsync(UploadRun run, SavedVersion saved)
    {
        // The version is committed. Housekeeping problems from here on must
        // never turn a committed upload into a failure.
        await TryAsync(() => blobStore.CompleteOperationAsync(run.OperationId, CancellationToken.None), run, "complete blob operation");
        await TryAsync(() => DisposeWorkspaceAsync(run.Extracted), run, "dispose extracted workspace");
        await TryAsync(() => DisposeWorkspaceAsync(run.Rendered), run, "dispose rendered workspace");
        await TryAsync(
            () => reporter.ReportCompletedAsync(
                run.OperationId,
                new UploadCompletion(saved.ServerDefinitionId, saved.ServerDefinitionVersionId),
                CancellationToken.None),
            run,
            "report completion");
    }

    private async Task FinishFailedAsync(
        UploadRun run,
        string errorCode,
        string message,
        IReadOnlyList<UploadIssue> issues,
        bool cancelled)
    {
        var allIssues = issues.ToList();

        var cleanupProblems = 0;
        async Task Cleanup(Func<Task> action, string description)
        {
            try
            {
                await action();
            }
            catch (Exception exception)
            {
                cleanupProblems++;
                logger.LogError(exception, "Upload {OperationId} cleanup step '{Step}' failed.", run.OperationId, description);
            }
        }

        await Cleanup(() => DisposeWorkspaceAsync(run.Rendered), "dispose rendered workspace");
        await Cleanup(() => DisposeWorkspaceAsync(run.Extracted), "dispose extracted workspace");
        await Cleanup(
            () => blobStore.AbortOperationAsync(run.OperationId, repository, CancellationToken.None),
            "abort blob operation");

        if (cleanupProblems > 0)
        {
            allIssues.Add(new UploadIssue(
                "cleanup_failed",
                "Temporary files could not be fully cleaned up; an operator will reconcile them."));
        }

        await TryAsync(
            () => reporter.ReportFailedAsync(
                run.OperationId,
                new UploadFailure(run.Stage, errorCode, message, allIssues, cancelled),
                CancellationToken.None),
            run,
            "report failure");
        run.Issues = allIssues;
    }

    private async Task TryAsync(Func<Task> action, UploadRun run, string description)
    {
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Upload {OperationId} step '{Step}' failed.", run.OperationId, description);
        }
    }

    private static async Task DisposeWorkspaceAsync(IWorkspaceDirectory? workspace)
    {
        if (workspace is not null)
        {
            await workspace.DisposeAsync();
        }
    }

    private static VersionUploadResult FailureResult(
        UploadRun run,
        string errorCode,
        string message,
        IReadOnlyList<UploadIssue> issues) =>
        new(
            run.OperationId,
            false,
            run.Stage,
            null,
            null,
            run.FileCount,
            run.TotalBytes,
            errorCode,
            message,
            run.Issues ?? issues);

    private sealed class UploadRun
    {
        public Guid OperationId { get; init; }
        public VersionUploadStage Stage { get; set; } = VersionUploadStage.Received;
        public IWorkspaceDirectory? Extracted { get; set; }
        public IWorkspaceDirectory? Rendered { get; set; }
        public int FileCount { get; set; }
        public long TotalBytes { get; set; }
        public IReadOnlyList<UploadIssue>? Issues { get; set; }
    }
}
