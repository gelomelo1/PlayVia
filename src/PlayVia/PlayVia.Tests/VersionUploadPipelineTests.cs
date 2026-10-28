using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;
using PlayVia.Infrastructure.Services;

namespace PlayVia.Tests;

public sealed class VersionUploadPipelineTests
{
    private static readonly Guid Owner = Guid.Parse("0199EF20-0000-7000-8000-0000000000A1");
    private static readonly Guid OtherOwner = Guid.Parse("0199EF20-0000-7000-8000-0000000000A2");
    private static readonly Guid GameId = Guid.Parse("0199EF20-0000-7000-8000-0000000000B1");

    private sealed class Recorder
    {
        public List<VersionUploadStage> Stages { get; } = [];
    }

    private sealed class RecordingReporter(IUploadProgressReporter inner, Recorder recorder) : IUploadProgressReporter
    {
        public Task<Guid> BeginAsync(UploadOperationStart start, CancellationToken cancellationToken) =>
            inner.BeginAsync(start, cancellationToken);

        public Task ReportStageAsync(Guid operationId, VersionUploadStage stage, CancellationToken cancellationToken)
        {
            recorder.Stages.Add(stage);
            return inner.ReportStageAsync(operationId, stage, cancellationToken);
        }

        public Task ReportCompletedAsync(Guid operationId, UploadCompletion completion, CancellationToken cancellationToken)
        {
            recorder.Stages.Add(VersionUploadStage.Completed);
            return inner.ReportCompletedAsync(operationId, completion, cancellationToken);
        }

        public Task ReportFailedAsync(Guid operationId, UploadFailure failure, CancellationToken cancellationToken)
        {
            recorder.Stages.Add(VersionUploadStage.Failed);
            return inner.ReportFailedAsync(operationId, failure, cancellationToken);
        }
    }

    private sealed class FailingSaveRepository(IVersionUploadRepository inner) : IVersionUploadRepository
    {
        public Task<TargetResolution> ResolveTargetAsync(
            Guid ownerUserId, Guid? serverDefinitionId, NewServerDefinitionData? newDefinition, string version, CancellationToken cancellationToken) =>
            inner.ResolveTargetAsync(ownerUserId, serverDefinitionId, newDefinition, version, cancellationToken);

        public Task<IReadOnlyDictionary<string, BlobInfo>> GetArtifactsByHashAsync(
            IReadOnlyCollection<string> hashes, CancellationToken cancellationToken) =>
            inner.GetArtifactsByHashAsync(hashes, cancellationToken);

        public Task<bool> IsReferencedAsync(string sha256, CancellationToken cancellationToken) =>
            inner.IsReferencedAsync(sha256, cancellationToken);

        public Task<SavedVersion> SaveVersionAsync(SaveVersionCommand command, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Simulated database failure with a secret=hunter2.");
    }

    private static UploadPipelineHost CreateHost(Recorder? recorder = null, bool failSave = false) =>
        UploadPipelineHost.Create(services =>
        {
            if (recorder is not null)
            {
                services.AddScoped<IUploadProgressReporter>(provider => new RecordingReporter(
                    provider.GetRequiredService<DatabaseUploadProgressReporter>(), recorder));
            }

            if (failSave)
            {
                services.AddScoped<IVersionUploadRepository>(provider =>
                    new FailingSaveRepository(ActivatorUtilities.CreateInstance<VersionUploadRepository>(provider)));
            }
        });

    private static async Task<Guid> AddDefinitionAsync(UploadPipelineHost host, Guid owner, string slug = "sample")
    {
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        var definition = new ServerDefinition
        {
            OwnerUserId = owner,
            GameId = GameId,
            Name = "Sample",
            Slug = slug,
            Description = "d"
        };
        database.ServerDefinitions.Add(definition);
        await database.SaveChangesAsync();
        return definition.Id;
    }

    private static async Task<VersionUploadResult> UploadAsync(
        UploadPipelineHost host,
        VersionUploadRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var scope = host.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IVersionUploadPipeline>()
            .UploadAsync(request, cancellationToken);
    }

    private static async Task<VersionUploadStatusDto> StatusAsync(
        UploadPipelineHost host,
        Guid operationId,
        Guid owner)
    {
        await using var scope = host.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IVersionUploadStatusReader>()
            .GetAsync(operationId, owner, default))!;
    }

    private static IReadOnlyDictionary<string, JsonElement> Values(string name, int players) =>
        new Dictionary<string, JsonElement>
        {
            ["server-name"] = JsonSerializer.SerializeToElement(name),
            ["max-players"] = JsonSerializer.SerializeToElement(players)
        };

    [Fact]
    public async Task SuccessfulUploadRunsEveryStageAndPersistsVersionFilesAndStatus()
    {
        var recorder = new Recorder();
        await using var host = CreateHost(recorder);
        string? renderedCompose = null;
        host.Runtime.OnStart = async request =>
        {
            await using var stream = await request.Workspace.OpenReadAsync("docker-compose.yml", default);
            renderedCompose = await new StreamReader(stream).ReadToEndAsync();
        };
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose(
            ("config/server.properties", "motd={{playvia.server-name}}\nliteral=\\{{playvia.server-name}}"),
            ("config/copy.properties", "same"),
            ("config/other-name.properties", "same"));

        var result = await UploadAsync(
            host,
            UploadPipelineHost.CreateRequest(archive, Owner, definitionId, values: Values("Smoke Test", 8)));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(VersionUploadStage.Completed, result.Stage);
        Assert.Equal(4, result.FileCount);

        // Every milestone, in order, ending with completion.
        Assert.Equal(
            [
                VersionUploadStage.ValidatingRequest, VersionUploadStage.ValidatingManifest,
                VersionUploadStage.InspectingArchive, VersionUploadStage.ValidatingTokens, VersionUploadStage.ValidatingFeatures,
                VersionUploadStage.PreparingSmokeTest, VersionUploadStage.StartingTestDeployment,
                VersionUploadStage.CheckingReadiness, VersionUploadStage.ProcessingArtifacts,
                VersionUploadStage.SavingVersion, VersionUploadStage.Completed
            ],
            recorder.Stages);

        // The container saw the rendered copy, not the template.
        Assert.Contains("SERVER_NAME: \"Smoke Test\"", renderedCompose);
        Assert.Contains("MAX_PLAYERS: \"8\"", renderedCompose);
        Assert.DoesNotContain("{{playvia.", renderedCompose);
        Assert.Equal(["start", "wait", "remove"], host.Runtime.Calls);

        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        var version = await database.ServerDefinitionVersions.SingleAsync();
        Assert.Equal(definitionId, version.ServerDefinitionId);
        Assert.Equal(ServerDefinitionVersionStatus.Published, version.Status);
        Assert.NotNull(version.PublishedAt);
        Assert.DoesNotContain("Smoke Test", version.ResolvedManifestJson);
        Assert.Contains("\"id\":\"server-name\"", version.ResolvedManifestJson);
        Assert.Equal(1, version.ManifestSchemaVersion);

        var files = await database.ServerDefinitionVersionFiles
            .Include(file => file.Artifact)
            .Where(file => file.ServerDefinitionVersionId == version.Id)
            .ToListAsync();
        Assert.Equal(
            ["config/copy.properties", "config/other-name.properties", "config/server.properties", "docker-compose.yml"],
            files.Select(file => file.Path).Order(StringComparer.Ordinal));

        // Identical bytes at different paths share one artifact and one blob.
        var copies = files.Where(file => file.Path.StartsWith("config/copy") || file.Path.StartsWith("config/other")).ToList();
        Assert.Equal(copies[0].ArtifactId, copies[1].ArtifactId);
        Assert.Equal(3, await database.Artifacts.CountAsync());
        Assert.Equal(3, host.PublishedBlobs().Count);

        // The stored content is the original template, with the token intact.
        var template = files.Single(file => file.Path == "docker-compose.yml").Artifact;
        await using var content = await scope.ServiceProvider.GetRequiredService<IArtifactBlobStore>()
            .OpenReadAsync(template.StorageKey, default);
        Assert.Contains("{{playvia.server-name}}", await new StreamReader(content).ReadToEndAsync());

        var status = await StatusAsync(host, result.OperationId, Owner);
        Assert.Equal(VersionUploadStatus.Succeeded, status.Status);
        Assert.Equal("completed", status.StageCode);
        Assert.Equal(version.Id, status.ServerDefinitionVersionId);
        Assert.NotNull(status.CompletedAt);

        Assert.Empty(host.StagedOrWorkspaceLeftovers());
        Assert.True(archive.CanRead);
    }

    [Fact]
    public async Task IdenticalFilesAcrossVersionsAndDefinitionsReuseArtifactsButKeepLogicalPaths()
    {
        await using var host = CreateHost();
        var first = await AddDefinitionAsync(host, Owner, "first");
        var second = await AddDefinitionAsync(host, OtherOwner, "second");

        using var v1 = ZipBuilder.WithCompose(("shared/data.txt", "shared bytes"));
        using var v2 = ZipBuilder.WithCompose(("renamed/other.txt", "shared bytes"));
        using var other = ZipBuilder.WithCompose(("data.txt", "shared bytes"));

        Assert.True((await UploadAsync(host, UploadPipelineHost.CreateRequest(v1, Owner, first, "1.0.0"))).Succeeded);
        Assert.True((await UploadAsync(host, UploadPipelineHost.CreateRequest(v2, Owner, first, "1.1.0"))).Succeeded);
        Assert.True((await UploadAsync(host, UploadPipelineHost.CreateRequest(other, OtherOwner, second, "1.0.0"))).Succeeded);

        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        Assert.Equal(2, await database.Artifacts.CountAsync());
        Assert.Equal(2, host.PublishedBlobs().Count);
        Assert.Equal(6, await database.ServerDefinitionVersionFiles.CountAsync());
        Assert.Equal(
            ["data.txt", "renamed/other.txt", "shared/data.txt"],
            (await database.ServerDefinitionVersionFiles.Select(file => file.Path).Distinct().ToListAsync())
                .Where(path => path.EndsWith(".txt")).Order(StringComparer.Ordinal));
        var sharedArtifactFiles = await database.ServerDefinitionVersionFiles
            .Where(file => file.Path.EndsWith(".txt"))
            .Select(file => file.ArtifactId)
            .Distinct()
            .CountAsync();
        Assert.Equal(1, sharedArtifactFiles);
    }

    [Fact]
    public async Task CreatesANewDefinitionTogetherWithItsFirstVersion()
    {
        await using var host = CreateHost();
        await using (var seedScope = host.CreateScope())
        {
            var seedDatabase = seedScope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
            seedDatabase.Games.Add(new Game { Id = GameId, ExternalProvider = "igdb", ExternalGameId = "1", IsActive = true });
            await seedDatabase.SaveChangesAsync();
        }

        using var archive = ZipBuilder.WithCompose();
        var request = UploadPipelineHost.CreateRequest(archive, Owner) with
        {
            NewServerDefinition = new NewServerDefinitionData(
                GameId, "My Server", "my-server", "desc", PublisherType.Community, ServerDefinitionVisibility.Private)
        };

        var result = await UploadAsync(host, request);

        Assert.True(result.Succeeded, result.ErrorMessage);
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        var definition = await database.ServerDefinitions.SingleAsync();
        Assert.Equal(result.ServerDefinitionId, definition.Id);
        Assert.Equal(Owner, definition.OwnerUserId);
        Assert.Equal(ServerDefinitionStatus.Published, definition.Status);
        Assert.Equal(definition.Id, (await database.ServerDefinitionVersions.SingleAsync()).ServerDefinitionId);
    }

    [Fact]
    public async Task UnpublishedUploadsAreSavedAsDrafts()
    {
        await using var host = CreateHost();
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose();

        var result = await UploadAsync(
            host, UploadPipelineHost.CreateRequest(archive, Owner, definitionId, publish: false));

        Assert.True(result.Succeeded);
        await using var scope = host.CreateScope();
        var version = await scope.ServiceProvider.GetRequiredService<PlayViaDbContext>()
            .ServerDefinitionVersions.SingleAsync();
        Assert.Equal(ServerDefinitionVersionStatus.Draft, version.Status);
        Assert.Null(version.PublishedAt);
    }

    [Theory]
    [InlineData("not json", "manifest_invalid", VersionUploadStage.ValidatingManifest)]
    [InlineData("{\"fields\":[],\"bindings\":[{\"id\":\"x\",\"field\":\"y\"}]}", "manifest_invalid", VersionUploadStage.ValidatingManifest)]
    public async Task InvalidManifestsStopBeforeTheArchiveIsTouched(string manifest, string code, VersionUploadStage stage)
    {
        await using var host = CreateHost();
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose();
        archive.Position = 5;

        var result = await UploadAsync(
            host, UploadPipelineHost.CreateRequest(archive, Owner, definitionId, manifest: manifest));

        Assert.False(result.Succeeded);
        Assert.Equal(code, result.ErrorCode);
        Assert.Equal(stage, result.Stage);
        Assert.Equal(5, archive.Position);
        Assert.Empty(host.Runtime.Calls);
        Assert.Empty(host.StagedOrWorkspaceLeftovers());
    }

    [Fact]
    public async Task FailuresReportTheStageAndASafeMessageAndNeverLookCompleted()
    {
        await using var host = CreateHost();
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose(("extra.yml", "x: {{playvia.surprise}}"));

        var result = await UploadAsync(host, UploadPipelineHost.CreateRequest(archive, Owner, definitionId));

        Assert.False(result.Succeeded);
        Assert.Equal("tokens_invalid", result.ErrorCode);
        Assert.Equal(VersionUploadStage.ValidatingTokens, result.Stage);
        var issue = Assert.Single(result.Issues);
        Assert.Equal(("extra.yml", "playvia.surprise"), (issue.Path, issue.TokenId));

        var status = await StatusAsync(host, result.OperationId, Owner);
        Assert.Equal(VersionUploadStatus.Failed, status.Status);
        Assert.Equal("validating_tokens", status.StageCode);
        Assert.Equal("tokens_invalid", status.ErrorCode);
        Assert.Equal("token_undeclared", Assert.Single(status.Issues).Code);

        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        Assert.Empty(await database.ServerDefinitionVersions.ToListAsync());
        Assert.Empty(await database.ServerDefinitionVersionFiles.ToListAsync());
        Assert.Empty(await database.Artifacts.ToListAsync());
        Assert.Empty(host.PublishedBlobs());
        Assert.Empty(host.StagedOrWorkspaceLeftovers());
        Assert.Empty(host.Runtime.Calls);
    }

    [Fact]
    public async Task ArchiveFailuresAreRejectedBeforeAnyPermanentStorageAndCleanUpTheWorkspace()
    {
        await using var host = CreateHost();
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose(("../escape.txt", "x"));

        var result = await UploadAsync(host, UploadPipelineHost.CreateRequest(archive, Owner, definitionId));

        Assert.Equal("archive_invalid", result.ErrorCode);
        Assert.Equal(VersionUploadStage.InspectingArchive, result.Stage);
        Assert.Empty(host.PublishedBlobs());
        Assert.Empty(host.StagedOrWorkspaceLeftovers());
    }

    [Fact]
    public async Task InvalidSmokeTestValuesAreRejectedBeforeAnythingStarts()
    {
        await using var host = CreateHost();
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose();

        var result = await UploadAsync(
            host,
            UploadPipelineHost.CreateRequest(archive, Owner, definitionId, values: Values("name", 9999)));

        Assert.Equal("smoke_test_configuration_invalid", result.ErrorCode);
        Assert.Equal(VersionUploadStage.PreparingSmokeTest, result.Stage);
        Assert.DoesNotContain(result.Issues, issue => issue.Message.Contains("9999"));
        Assert.Empty(host.Runtime.Calls);
        Assert.Empty(host.StagedOrWorkspaceLeftovers());
    }

    [Fact]
    public async Task FailedReadinessRemovesTheDeploymentAndPersistsNothing()
    {
        await using var host = CreateHost();
        host.Runtime.ReadinessFailure = new ContainerRuntimeException(
            ContainerFailureKind.NotReady, "The service 'game' did not become ready within 300 seconds.");
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose(("data.txt", "x"));

        var result = await UploadAsync(host, UploadPipelineHost.CreateRequest(archive, Owner, definitionId));

        Assert.False(result.Succeeded);
        Assert.Equal("smoke_test_not_ready", result.ErrorCode);
        Assert.Equal(VersionUploadStage.CheckingReadiness, result.Stage);
        Assert.Equal(["start", "wait", "remove"], host.Runtime.Calls);
        Assert.Empty(host.PublishedBlobs());
        Assert.Empty(host.StagedOrWorkspaceLeftovers());
        await using var scope = host.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<PlayViaDbContext>().ServerDefinitionVersions.ToListAsync());
    }

    [Theory]
    [InlineData(ContainerFailureKind.RuntimeUnavailable, "container_runtime_unavailable")]
    [InlineData(ContainerFailureKind.PolicyViolation, "compose_policy_violation")]
    [InlineData(ContainerFailureKind.StartFailed, "smoke_test_start_failed")]
    public async Task ContainerFailuresMapToSpecificErrors(ContainerFailureKind kind, string code)
    {
        await using var host = CreateHost();
        host.Runtime.StartFailure = new ContainerRuntimeException(
            kind,
            "Explained.",
            [new UploadIssue("compose_policy_violation", "The service 'game' requests privileged mode.", "docker-compose.yml")]);
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose();

        var result = await UploadAsync(host, UploadPipelineHost.CreateRequest(archive, Owner, definitionId));

        Assert.Equal(code, result.ErrorCode);
        Assert.Equal(VersionUploadStage.StartingTestDeployment, result.Stage);
        Assert.Contains(result.Issues, issue => issue.Message.Contains("privileged"));
        Assert.Empty(host.PublishedBlobs());
    }

    [Fact]
    public async Task CleanupProblemsAreRecordedSeparatelyAndNeverReplaceThePrimaryFailure()
    {
        await using var host = CreateHost();
        host.Runtime.ReadinessFailure = new ContainerRuntimeException(ContainerFailureKind.NotReady, "Not ready.");
        host.Runtime.RemoveFailure = new IOException("docker daemon vanished at /var/run/docker.sock");
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose();

        var result = await UploadAsync(host, UploadPipelineHost.CreateRequest(archive, Owner, definitionId));

        Assert.Equal("smoke_test_not_ready", result.ErrorCode);
        Assert.Equal("Not ready.", result.ErrorMessage);
        var cleanup = Assert.Single(result.Issues, issue => issue.Code == "cleanup_failed");
        Assert.DoesNotContain("docker.sock", cleanup.Message);
    }

    [Fact]
    public async Task CancellationDuringTheSmokeTestStopsTheDeploymentCleansUpAndMarksTheUploadCancelled()
    {
        await using var host = CreateHost();
        using var cancellation = new CancellationTokenSource();
        host.Runtime.OnWait = async token =>
        {
            await cancellation.CancelAsync();
            token.ThrowIfCancellationRequested();
        };
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose(("a.txt", "x"));
        var request = UploadPipelineHost.CreateRequest(archive, Owner, definitionId);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => UploadAsync(host, request, cancellation.Token));

        Assert.Equal(["start", "wait", "remove"], host.Runtime.Calls);
        Assert.Empty(host.StagedOrWorkspaceLeftovers());
        Assert.Empty(host.PublishedBlobs());
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        var operation = await database.VersionUploadOperations.SingleAsync();
        Assert.Equal(VersionUploadStatus.Cancelled, operation.Status);
        Assert.Empty(await database.ServerDefinitionVersions.ToListAsync());
    }

    [Fact]
    public async Task DatabaseFailureAfterPublishingCompensatesByRemovingNewBlobs()
    {
        await using var host = CreateHost(failSave: true);
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose(("data.txt", "x"));

        var result = await UploadAsync(host, UploadPipelineHost.CreateRequest(archive, Owner, definitionId));

        Assert.False(result.Succeeded);
        Assert.Equal("upload_internal_error", result.ErrorCode);
        Assert.Equal(VersionUploadStage.SavingVersion, result.Stage);
        Assert.DoesNotContain("hunter2", result.ErrorMessage);
        Assert.Empty(host.PublishedBlobs());
        Assert.Empty(host.StagedOrWorkspaceLeftovers());

        var status = await StatusAsync(host, result.OperationId, Owner);
        Assert.Equal(VersionUploadStatus.Failed, status.Status);
        Assert.DoesNotContain("hunter2", status.ErrorMessage);
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        Assert.Empty(await database.ServerDefinitionVersions.ToListAsync());
        Assert.Empty(await database.Artifacts.ToListAsync());
    }

    [Fact]
    public async Task FailedUploadDoesNotDeleteContentReferencedByAnotherVersion()
    {
        await using var successHost = CreateHost();
        var definitionId = await AddDefinitionAsync(successHost, Owner);
        using var first = ZipBuilder.WithCompose(("shared.txt", "shared"));
        Assert.True((await UploadAsync(successHost, UploadPipelineHost.CreateRequest(first, Owner, definitionId, "1.0.0"))).Succeeded);
        var blobsBefore = successHost.PublishedBlobs();

        // Same database and storage, but the next upload fails at save time.
        await using var failScope = successHost.CreateScope();
        var pipeline = CreateFailingSavePipeline(failScope.ServiceProvider);
        using var second = ZipBuilder.WithCompose(("shared.txt", "shared"), ("new.txt", "brand new"));
        var result = await pipeline.UploadAsync(
            UploadPipelineHost.CreateRequest(second, Owner, definitionId, "2.0.0"), default);

        Assert.False(result.Succeeded);
        var blobsAfter = successHost.PublishedBlobs();
        Assert.All(blobsBefore, blob => Assert.Contains(blob, blobsAfter));
        Assert.Equal(blobsBefore.Count, blobsAfter.Count);
        await using var scope = successHost.CreateScope();
        Assert.Single(await scope.ServiceProvider.GetRequiredService<PlayViaDbContext>().ServerDefinitionVersions.ToListAsync());
    }

    private static IVersionUploadPipeline CreateFailingSavePipeline(IServiceProvider scoped) =>
        ActivatorUtilities.CreateInstance<PlayVia.Application.Services.VersionUploadPipeline>(
            scoped,
            new FailingSaveRepository(ActivatorUtilities.CreateInstance<VersionUploadRepository>(scoped)));

    [Fact]
    public async Task RejectsDuplicateVersionLabelsAndForeignDefinitionsWithoutRevealingOwnership()
    {
        await using var host = CreateHost();
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var first = ZipBuilder.WithCompose();
        Assert.True((await UploadAsync(host, UploadPipelineHost.CreateRequest(first, Owner, definitionId))).Succeeded);

        using var duplicate = ZipBuilder.WithCompose();
        var duplicateResult = await UploadAsync(host, UploadPipelineHost.CreateRequest(duplicate, Owner, definitionId));
        using var foreign = ZipBuilder.WithCompose();
        var foreignResult = await UploadAsync(host, UploadPipelineHost.CreateRequest(foreign, OtherOwner, definitionId, "9.9.9"));
        using var missing = ZipBuilder.WithCompose();
        var missingResult = await UploadAsync(host, UploadPipelineHost.CreateRequest(missing, OtherOwner, Guid.NewGuid(), "9.9.9"));

        Assert.Contains(duplicateResult.Issues, issue => issue.Code == "version_exists");
        Assert.Equal(VersionUploadStage.ValidatingRequest, duplicateResult.Stage);
        Assert.Equal(foreignResult.Issues.Select(issue => issue.Message), missingResult.Issues.Select(issue => issue.Message));
        Assert.Contains(foreignResult.Issues, issue => issue.Code == "target_not_found");
    }

    [Fact]
    public async Task EnforcesTheDefinitionQuotaOnLogicalBytesEvenWhenContentIsDeduplicated()
    {
        await using var host = UploadPipelineHost.Create(services =>
            services.AddSingleton(new PackageLimits { MaxDefinitionLogicalBytes = 1400 }));
        var definitionId = await AddDefinitionAsync(host, Owner);
        var content = new string('q', 600);
        using var first = ZipBuilder.WithCompose(("data.txt", content));
        var firstResult = await UploadAsync(host, UploadPipelineHost.CreateRequest(first, Owner, definitionId, "1.0.0"));
        Assert.True(firstResult.Succeeded, firstResult.ErrorMessage);

        // Identical bytes (physically free) still count against the logical quota.
        using var second = ZipBuilder.WithCompose(("data.txt", content));
        var secondResult = await UploadAsync(host, UploadPipelineHost.CreateRequest(second, Owner, definitionId, "2.0.0"));

        Assert.Equal("definition_quota_exceeded", secondResult.ErrorCode);
        Assert.Equal(VersionUploadStage.InspectingArchive, secondResult.Stage);
    }

    [Fact]
    public async Task RejectsInvalidRequestsBeforeAnyWork()
    {
        await using var host = CreateHost();
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose();

        var result = await UploadAsync(
            host,
            UploadPipelineHost.CreateRequest(archive, Owner, definitionId, version: "bad version!") with
            {
                SmokeTest = new SmokeTestConfiguration(
                    new Dictionary<string, JsonElement>(),
                    new ReadinessProbe(ReadinessProbeKind.Tcp, "bad service;rm -rf /"))
            });

        Assert.Equal("request_invalid", result.ErrorCode);
        Assert.Contains(result.Issues, issue => issue.Code == "version_invalid");
        Assert.Contains(result.Issues, issue => issue.Code == "probe_invalid");
        Assert.Empty(host.Runtime.Calls);
    }

    [Fact]
    public async Task StatusIsOnlyVisibleToItsOwner()
    {
        await using var host = CreateHost();
        var definitionId = await AddDefinitionAsync(host, Owner);
        using var archive = ZipBuilder.WithCompose();
        var result = await UploadAsync(host, UploadPipelineHost.CreateRequest(archive, Owner, definitionId));

        await using var scope = host.CreateScope();
        var reader = scope.ServiceProvider.GetRequiredService<IVersionUploadStatusReader>();

        Assert.NotNull(await reader.GetAsync(result.OperationId, Owner, default));
        Assert.Null(await reader.GetAsync(result.OperationId, OtherOwner, default));
    }
}
