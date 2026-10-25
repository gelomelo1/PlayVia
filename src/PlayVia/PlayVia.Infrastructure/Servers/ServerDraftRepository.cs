using Microsoft.EntityFrameworkCore;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Entities;
using PlayVia.Infrastructure.Persistence;

namespace PlayVia.Infrastructure.Servers;

// Owner-scoped draft persistence. Every query filters by owner, so another
// user's draft is indistinguishable from a missing one. Deleting a draft
// removes only its row: drafts never own infrastructure.
public sealed class ServerDraftRepository(PlayViaDbContext database) : IServerDraftRepository
{
    public async Task<IReadOnlyList<ServerDraftEntry>> ListAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken) =>
        await Query(ownerUserId, draftId: null).ToListAsync(cancellationToken);

    public async Task<ServerDraftEntry?> GetAsync(
        Guid ownerUserId,
        Guid draftId,
        CancellationToken cancellationToken) =>
        await Query(ownerUserId, draftId).FirstOrDefaultAsync(cancellationToken);

    public async Task<Guid> AddAsync(
        Guid ownerUserId,
        SaveDraftCommand command,
        CancellationToken cancellationToken)
    {
        database.ChangeTracker.Clear();
        await ValidateReferencesAsync(ownerUserId, command, cancellationToken);
        var draft = new ServerDraft
        {
            OwnerUserId = ownerUserId,
            CreatedByUserId = ownerUserId
        };
        Apply(draft, command);
        database.ServerDrafts.Add(draft);
        await database.SaveChangesAsync(cancellationToken);
        database.ChangeTracker.Clear();
        return draft.Id;
    }

    public async Task<bool> UpdateAsync(
        Guid ownerUserId,
        Guid draftId,
        SaveDraftCommand command,
        CancellationToken cancellationToken)
    {
        database.ChangeTracker.Clear();
        var draft = await database.ServerDrafts.FirstOrDefaultAsync(
            item => item.Id == draftId && item.OwnerUserId == ownerUserId,
            cancellationToken);
        if (draft is null)
        {
            return false;
        }

        await ValidateReferencesAsync(ownerUserId, command, cancellationToken);
        Apply(draft, command);
        draft.UpdatedByUserId = ownerUserId;
        await database.SaveChangesAsync(cancellationToken);
        database.ChangeTracker.Clear();
        return true;
    }

    public async Task<bool> DeleteAsync(
        Guid ownerUserId,
        Guid draftId,
        CancellationToken cancellationToken)
    {
        database.ChangeTracker.Clear();
        var draft = await database.ServerDrafts.FirstOrDefaultAsync(
            item => item.Id == draftId && item.OwnerUserId == ownerUserId,
            cancellationToken);
        if (draft is null)
        {
            return false;
        }

        database.ServerDrafts.Remove(draft);
        await database.SaveChangesAsync(cancellationToken);
        database.ChangeTracker.Clear();
        return true;
    }

    public Task<bool> CanReferenceVersionAsync(
        Guid ownerUserId,
        Guid versionId,
        CancellationToken cancellationToken) =>
        database.ServerDefinitionVersions
            .AsNoTracking()
            .Where(ServerVersionQueries.Launchable(ownerUserId))
            .AnyAsync(version => version.Id == versionId, cancellationToken);

    private async Task ValidateReferencesAsync(
        Guid ownerUserId,
        SaveDraftCommand command,
        CancellationToken cancellationToken)
    {
        var issues = new List<ServerIssue>();
        if (command.DeploymentTargetId is { } targetId &&
            !await database.DeploymentTargets.AnyAsync(
                target => target.Id == targetId && target.OwnerUserId == ownerUserId, cancellationToken))
        {
            issues.Add(new ServerIssue(
                "deployment_target_invalid", "The selected deployment target is not available.", "deploymentTargetId"));
        }

        if (command.HostingProviderId is { } providerId &&
            !await database.HostingProviders.AnyAsync(provider => provider.Id == providerId, cancellationToken))
        {
            issues.Add(new ServerIssue(
                "hosting_provider_invalid", "The selected hosting provider does not exist.", "hostingProviderId"));
        }

        if (issues.Count > 0)
        {
            throw new ServerRequestException(
                ServerRequestFailureKind.Validation,
                "request_invalid",
                issues[0].Message,
                issues);
        }
    }

    private static void Apply(ServerDraft draft, SaveDraftCommand command)
    {
        draft.ServerDefinitionVersionId = command.ServerDefinitionVersionId;
        draft.Name = command.Name;
        draft.ConfigurationJson = command.ConfigurationJson;
        draft.HostingMode = command.HostingMode;
        draft.DeploymentTargetId = command.DeploymentTargetId;
        draft.HostingProviderId = command.HostingProviderId;
    }

    private IQueryable<ServerDraftEntry> Query(Guid ownerUserId, Guid? draftId) =>
        database.ServerDrafts
            .AsNoTracking()
            .Where(draft => draft.OwnerUserId == ownerUserId)
            .Where(draft => draftId == null || draft.Id == draftId)
            .OrderByDescending(draft => draft.UpdatedAt ?? draft.CreatedAt)
            .ThenByDescending(draft => draft.Id)
            .Select(draft => new ServerDraftEntry(
                draft.Id,
                draft.Name,
                draft.ServerDefinitionVersion.ServerDefinition.GameId,
                draft.ServerDefinitionVersion.ServerDefinition.Game.ExternalProvider,
                draft.ServerDefinitionVersion.ServerDefinition.Game.ExternalGameId,
                draft.ServerDefinitionVersion.ServerDefinitionId,
                draft.ServerDefinitionVersion.ServerDefinition.Name,
                draft.ServerDefinitionVersionId,
                draft.ServerDefinitionVersion.Version,
                draft.ConfigurationJson,
                draft.HostingMode,
                draft.DeploymentTargetId,
                draft.HostingProviderId,
                database.ServerDefinitionVersions
                    .Where(ServerVersionQueries.Launchable(ownerUserId))
                    .Any(version => version.Id == draft.ServerDefinitionVersionId),
                draft.CreatedAt,
                draft.UpdatedAt));
}
