using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Mappings;
using PlayVia.Application.Validations;

namespace PlayVia.Application.Services;

// Drafts store wizard selections only. Values are checked structurally when
// saved (a draft may be incomplete) and fully when launched.
public sealed class ServerDraftService(
    IServerDraftRepository repository,
    GameMetadataLookup metadata) : IServerDraftService
{
    private const string NotLaunchableReason =
        "The selected version is no longer available for new servers. Resume editing to choose another version.";

    public async Task<IReadOnlyList<ServerDraftDto>> ListAsync(
        Guid ownerUserId,
        CancellationToken cancellationToken) =>
        await ToDtosAsync(await repository.ListAsync(ownerUserId, cancellationToken), cancellationToken);

    public async Task<ServerDraftDto?> GetAsync(
        Guid ownerUserId,
        Guid draftId,
        CancellationToken cancellationToken)
    {
        var entry = await repository.GetAsync(ownerUserId, draftId, cancellationToken);
        return entry is null ? null : (await ToDtosAsync([entry], cancellationToken)).Single();
    }

    public async Task<ServerDraftDto> CreateAsync(
        Guid ownerUserId,
        SaveServerDraftRequest request,
        CancellationToken cancellationToken)
    {
        var command = await ValidateAsync(ownerUserId, request, cancellationToken);
        var id = await repository.AddAsync(ownerUserId, command, cancellationToken);
        return (await GetAsync(ownerUserId, id, cancellationToken))!;
    }

    public async Task<ServerDraftDto> UpdateAsync(
        Guid ownerUserId,
        Guid draftId,
        SaveServerDraftRequest request,
        CancellationToken cancellationToken)
    {
        var command = await ValidateAsync(ownerUserId, request, cancellationToken);
        if (!await repository.UpdateAsync(ownerUserId, draftId, command, cancellationToken))
        {
            throw ServerRequestException.NotFound("Draft");
        }

        return (await GetAsync(ownerUserId, draftId, cancellationToken))!;
    }

    // Removes only the draft record: a draft never owns infrastructure.
    public async Task DeleteAsync(
        Guid ownerUserId,
        Guid draftId,
        CancellationToken cancellationToken)
    {
        if (!await repository.DeleteAsync(ownerUserId, draftId, cancellationToken))
        {
            throw ServerRequestException.NotFound("Draft");
        }
    }

    private async Task<SaveDraftCommand> ValidateAsync(
        Guid ownerUserId,
        SaveServerDraftRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var issues = ServerRequestValidator.ValidateDraft(request);
        if (issues.Count > 0)
        {
            throw new ServerRequestException(
                ServerRequestFailureKind.Validation,
                "request_invalid",
                issues.Count == 1 ? issues[0].Message : $"The draft is invalid. {issues.Count} problems were found.",
                issues);
        }

        if (!await repository.CanReferenceVersionAsync(ownerUserId, request.ServerDefinitionVersionId, cancellationToken))
        {
            throw new ServerRequestException(
                ServerRequestFailureKind.Validation,
                "version_unavailable",
                "The selected server definition version is not available for new servers.",
                [new ServerIssue("version_unavailable", "The selected version is not available.", "serverDefinitionVersionId")]);
        }

        return new SaveDraftCommand(
            request.ServerDefinitionVersionId,
            ServerRequestValidator.NormalizeName(request.Name),
            ServerRequestValidator.SerializeConfiguration(request.Configuration),
            request.HostingMode,
            request.DeploymentTargetId,
            request.HostingProviderId);
    }

    private async Task<IReadOnlyList<ServerDraftDto>> ToDtosAsync(
        IReadOnlyList<ServerDraftEntry> entries,
        CancellationToken cancellationToken)
    {
        var games = await metadata.GetAsync(
            entries.Select(entry => (entry.GameExternalProvider, entry.GameExternalId)),
            cancellationToken);
        return entries
            .Select(entry => new ServerDraftDto(
                entry.Id,
                entry.Name,
                MyServersMappings.ToGame(
                    entry.GameId,
                    games.GetValueOrDefault((entry.GameExternalProvider, entry.GameExternalId))),
                new ServerDefinitionInfoDto(
                    entry.ServerDefinitionId,
                    entry.ServerDefinitionName,
                    entry.ServerDefinitionVersionId,
                    entry.Version),
                ServerRequestValidator.DeserializeConfiguration(entry.ConfigurationJson),
                entry.HostingMode,
                entry.DeploymentTargetId,
                entry.HostingProviderId,
                entry.IsVersionLaunchable,
                entry.IsVersionLaunchable ? null : NotLaunchableReason,
                entry.CreatedAt,
                entry.UpdatedAt ?? entry.CreatedAt))
            .ToArray();
    }
}
