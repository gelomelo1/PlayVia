using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Tests;

public sealed class ServerDraftTests
{
    private static SaveServerDraftRequest Draft(Guid versionId, string name = "Draft", object? serverName = null) =>
        new(
            versionId,
            name,
            new Dictionary<string, JsonElement>
            {
                ["server-name"] = JsonSerializer.SerializeToElement(serverName ?? "Draft World"),
                ["max-players"] = JsonSerializer.SerializeToElement(4)
            },
            HostingMode.Test);

    private static async Task<T> WithDraftsAsync<T>(ServerLifecycleHost host, Func<IServerDraftService, Task<T>> action)
    {
        await using var scope = host.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IServerDraftService>());
    }

    private static async Task<(int Instances, int Operations)> CountsAsync(ServerLifecycleHost host)
    {
        await using var scope = host.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
        return (await database.ServerInstances.CountAsync(), await database.ServerOperations.CountAsync());
    }

    [Fact]
    public async Task SavingUpdatingAndDeletingADraftNeverCreatesInfrastructure()
    {
        await using var host = ServerLifecycleHost.Create();
        var versionId = await host.PublishVersionAsync();

        var created = await WithDraftsAsync(host, drafts => drafts.CreateAsync(ServerLifecycleHost.Owner, Draft(versionId), default));
        Assert.Equal("Draft", created.Name);
        Assert.Equal(versionId, created.Definition.VersionId);
        Assert.Equal("Draft World", created.Configuration["server-name"].GetString());
        Assert.True(created.IsLaunchable);

        var updated = await WithDraftsAsync(host, drafts => drafts.UpdateAsync(
            ServerLifecycleHost.Owner, created.Id, Draft(versionId, "Renamed"), default));
        Assert.Equal("Renamed", updated.Name);
        Assert.Single(await WithDraftsAsync(host, drafts => drafts.ListAsync(ServerLifecycleHost.Owner, default)));

        await WithDraftsAsync(host, async drafts =>
        {
            await drafts.DeleteAsync(ServerLifecycleHost.Owner, created.Id, default);
            return true;
        });

        Assert.Empty(await WithDraftsAsync(host, drafts => drafts.ListAsync(ServerLifecycleHost.Owner, default)));
        Assert.Equal((0, 0), await CountsAsync(host));
        Assert.Empty(host.Runtime.Calls);
        Assert.Empty(host.Dispatcher.Dispatched);
    }

    [Fact]
    public async Task DraftsMayBeIncompleteButMustReferenceAUsableVersion()
    {
        await using var host = ServerLifecycleHost.Create();
        var versionId = await host.PublishVersionAsync();

        // Values that would fail validation are allowed in a draft.
        var draft = await WithDraftsAsync(host, drafts =>
            drafts.CreateAsync(ServerLifecycleHost.Owner, Draft(versionId, serverName: "!"), default));
        Assert.Equal("!", draft.Configuration["server-name"].GetString());

        var missingVersion = await Assert.ThrowsAsync<ServerRequestException>(() => WithDraftsAsync(host, drafts =>
            drafts.CreateAsync(ServerLifecycleHost.Owner, Draft(Guid.NewGuid()), default)));
        Assert.Equal("version_unavailable", missingVersion.ErrorCode);

        var unnamed = await Assert.ThrowsAsync<ServerRequestException>(() => WithDraftsAsync(host, drafts =>
            drafts.CreateAsync(ServerLifecycleHost.Owner, Draft(versionId, name: " "), default)));
        Assert.Equal("request_invalid", unnamed.ErrorCode);
    }

    [Fact]
    public async Task OtherUsersCannotReadUpdateDeleteOrLaunchADraft()
    {
        await using var host = ServerLifecycleHost.Create();
        var versionId = await host.PublishVersionAsync();
        var draft = await WithDraftsAsync(host, drafts => drafts.CreateAsync(ServerLifecycleHost.Owner, Draft(versionId), default));
        var other = ServerLifecycleHost.OtherOwner;

        Assert.Null(await WithDraftsAsync(host, drafts => drafts.GetAsync(other, draft.Id, default)));
        Assert.Empty(await WithDraftsAsync(host, drafts => drafts.ListAsync(other, default)));
        var update = await Assert.ThrowsAsync<ServerRequestException>(() => WithDraftsAsync(host, drafts =>
            drafts.UpdateAsync(other, draft.Id, Draft(versionId, "Stolen"), default)));
        Assert.Equal(ServerRequestFailureKind.NotFound, update.Kind);
        var delete = await Assert.ThrowsAsync<ServerRequestException>(() => WithDraftsAsync(host, async drafts =>
        {
            await drafts.DeleteAsync(other, draft.Id, default);
            return true;
        }));
        Assert.Equal(ServerRequestFailureKind.NotFound, delete.Kind);

        await using (var scope = host.CreateScope())
        {
            var launch = await Assert.ThrowsAsync<ServerRequestException>(() =>
                scope.ServiceProvider.GetRequiredService<IServerLifecycleService>()
                    .LaunchDraftAsync(other, draft.Id, new LaunchServerDraftRequest(), default));
            Assert.Equal(ServerRequestFailureKind.NotFound, launch.Kind);
        }

        Assert.Equal("Draft", (await WithDraftsAsync(host, drafts => drafts.GetAsync(ServerLifecycleHost.Owner, draft.Id, default)))!.Name);
    }

    [Fact]
    public async Task LaunchingRevalidatesCreatesTheServerAndRemovesTheDraft()
    {
        await using var host = ServerLifecycleHost.Create();
        var versionId = await host.PublishVersionAsync();
        var invalid = await WithDraftsAsync(host, drafts =>
            drafts.CreateAsync(ServerLifecycleHost.Owner, Draft(versionId, "Invalid", serverName: "!"), default));
        var valid = await WithDraftsAsync(host, drafts =>
            drafts.CreateAsync(ServerLifecycleHost.Owner, Draft(versionId, "Valid"), default));

        await using var scope = host.CreateScope();
        var lifecycle = scope.ServiceProvider.GetRequiredService<IServerLifecycleService>();

        var rejected = await Assert.ThrowsAsync<ServerRequestException>(() =>
            lifecycle.LaunchDraftAsync(ServerLifecycleHost.Owner, invalid.Id, new LaunchServerDraftRequest(), default));
        Assert.Equal("configuration_invalid", rejected.ErrorCode);
        Assert.NotNull(await WithDraftsAsync(host, drafts => drafts.GetAsync(ServerLifecycleHost.Owner, invalid.Id, default)));

        var accepted = await lifecycle.LaunchDraftAsync(
            ServerLifecycleHost.Owner, valid.Id, new LaunchServerDraftRequest("launch-key-0001"), default);
        Assert.Equal(ServerOperationType.Create, accepted.Type);
        Assert.Null(await WithDraftsAsync(host, drafts => drafts.GetAsync(ServerLifecycleHost.Owner, valid.Id, default)));
        var instance = await host.InstanceAsync(accepted.ServerId);
        Assert.Equal("Valid", instance.Name);
        Assert.Contains("Draft World", instance.ConfigurationJson);
        Assert.Equal([accepted.OperationId], host.Dispatcher.Dispatched);
    }

    [Fact]
    public async Task DraftOfAVersionThatIsNoLongerOfferedIsNotLaunchable()
    {
        await using var host = ServerLifecycleHost.Create();
        var versionId = await host.PublishVersionAsync();
        var draft = await WithDraftsAsync(host, drafts => drafts.CreateAsync(ServerLifecycleHost.Owner, Draft(versionId), default));
        await using (var scope = host.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<PlayViaDbContext>();
            var version = await database.ServerDefinitionVersions.SingleAsync(item => item.Id == versionId);
            version.Status = ServerDefinitionVersionStatus.Archived;
            await database.SaveChangesAsync();
        }

        var listed = Assert.Single(await WithDraftsAsync(host, drafts => drafts.ListAsync(ServerLifecycleHost.Owner, default)));
        Assert.False(listed.IsLaunchable);
        Assert.NotNull(listed.LaunchBlockedReason);

        await using var lifecycleScope = host.CreateScope();
        var rejected = await Assert.ThrowsAsync<ServerRequestException>(() =>
            lifecycleScope.ServiceProvider.GetRequiredService<IServerLifecycleService>()
                .LaunchDraftAsync(ServerLifecycleHost.Owner, draft.Id, new LaunchServerDraftRequest(), default));
        Assert.Equal("version_unavailable", rejected.ErrorCode);
    }

    [Fact]
    public async Task CreatingFromTheWizardWithADraftIdRemovesOnlyAnOwnedDraft()
    {
        await using var host = ServerLifecycleHost.Create();
        var versionId = await host.PublishVersionAsync();
        var draft = await WithDraftsAsync(host, drafts => drafts.CreateAsync(ServerLifecycleHost.Owner, Draft(versionId), default));

        var foreign = await Assert.ThrowsAsync<ServerRequestException>(() => host.CreateServerAsync(
            versionId,
            ServerLifecycleHost.OtherOwner,
            ServerLifecycleHost.CreateRequest(versionId, draftId: draft.Id)));
        Assert.Equal(ServerRequestFailureKind.NotFound, foreign.Kind);
        Assert.Equal((0, 0), await CountsAsync(host));

        await host.CreateServerAsync(versionId, request: ServerLifecycleHost.CreateRequest(versionId, draftId: draft.Id));
        Assert.Empty(await WithDraftsAsync(host, drafts => drafts.ListAsync(ServerLifecycleHost.Owner, default)));
    }
}
