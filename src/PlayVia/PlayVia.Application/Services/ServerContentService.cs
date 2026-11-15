using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Validations;
using PlayVia.Application.Services.Adapters;
using PlayVia.Domain.Enums;
using PlayVia.Domain.Validations;

namespace PlayVia.Application.Services;

// Mods and worlds of one server. Uploaded archives are untrusted: they are
// inspected without extraction, extracted with byte counting into a disposable
// workspace, validated by the adapter, and only the accepted files are kept
// in a durable upload directory for the operation that stages them. Clients
// name files and worlds, never paths; directories come from the adapter.
public sealed class ServerContentService(
    IServerManagementRepository repository,
    IServerLifecycleService lifecycle,
    ServerCapabilityEvaluator capabilities,
    IDeploymentStrategyResolver strategies,
    IGameAdapterRegistry adapters,
    IGameMonitorRegistry monitorRegistry,
    IPackageArchiveReader archiveReader,
    IWorkspaceProvider workspaces,
    IServerUploadStore uploads,
    ServerContentLimits limits,
    ServerLifecycleOptions options,
    ILogger<ServerContentService> logger) : IServerContentService
{
    public async Task<ServerModsDto> GetModsAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken)
    {
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        var feature = capabilities.Evaluate(context, FeatureKeys.ModManagement);
        var layout = Layout(context);
        var empty = new ServerModsDto(
            feature, layout?.ModsDirectory, layout?.StagedModsDirectory, [], [], Limits(limits.Mods), null, layout?.ModUploadHint);
        if (feature.Availability != FeatureAvailability.Available || layout?.ModsDirectory is null)
        {
            return empty;
        }

        try
        {
            var files = await ListAsync(
                context, layout, ContainerFileCommands.ListFiles(layout.ModsDirectory, layout.StagedModsDirectory!), ContainerFileCommands.ParseFiles, cancellationToken);
            return empty with
            {
                Active = Items(files, layout.ModsDirectory),
                Staged = Items(files, layout.StagedModsDirectory!)
            };
        }
        catch (DeploymentException exception)
        {
            logger.LogInformation(exception, "Mods of server {ServerId} could not be listed.", serverId);
            return empty with { ListingError = ListingError(exception, "mod folders") };
        }
    }

    public async Task<ContentUploadAcceptedDto> UploadModsAsync(
        Guid ownerUserId,
        Guid serverId,
        Stream archive,
        CancellationToken cancellationToken)
    {
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        capabilities.Require(context, FeatureKeys.ModManagement);
        RequireIdle(context);
        var adapter = ContentAdapter(context);
        return await UploadAsync(
            ownerUserId,
            context,
            ServerOperationType.ManageMods,
            limits.Mods,
            archive,
            null,
            (extracted, files, token) => adapter.ValidateModsAsync(context.AdapterConfigurationJson!, extracted, files, token),
            cancellationToken);
    }

    public async Task<ServerOperationAcceptedDto> ChangeModAsync(
        Guid ownerUserId,
        Guid serverId,
        bool activate,
        ModChangeRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ServerManagementService.RequireBackupDecision(request.Backup);
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        capabilities.Require(context, FeatureKeys.ModManagement);
        if (!ServerContentNamePolicy.IsValidModFileName(request.FileName, Layout(context)?.ModFileExtension))
        {
            throw Invalid("mod_invalid_name", "The mod file name is invalid.", "fileName");
        }

        var restart = request.Restart ?? new ServerRestartOptions();
        ServerRestartValidation.Require(context, restart, capabilities, adapters);
        return await lifecycle.AcceptAsync(
            new ServerOperationCommand(
                ownerUserId,
                serverId,
                ServerOperationType.ManageMods,
                request.IdempotencyKey,
                new ServerOperationPayload
                {
                    Action = activate ? ContentAction.Activate : ContentAction.Deactivate,
                    Name = request.FileName,
                    Backup = request.Backup.BackupRequested,
                    Mode = restart.Mode,
                    WarnPlayers = restart.WarnPlayers,
                    WarningMessage = restart.WarningMessage?.Trim() is { Length: > 0 } message ? message : null
                }.Serialize()),
            cancellationToken);
    }

    public async Task<ServerWorldsDto> GetWorldsAsync(Guid ownerUserId, Guid serverId, CancellationToken cancellationToken)
    {
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        var feature = capabilities.Evaluate(context, FeatureKeys.WorldManagement);
        var layout = Layout(context);
        var empty = new ServerWorldsDto(
            feature, layout?.ActiveWorld, [], Limits(limits.Worlds), null, layout?.WorldNameFile is not null, layout?.WorldUploadHint);
        if (feature.Availability != FeatureAvailability.Available || layout?.StagedWorldsDirectory is null)
        {
            return empty;
        }

        string? activeWorld;
        try
        {
            activeWorld = await ActiveWorldAsync(context, layout, cancellationToken);
        }
        catch (IOException exception)
        {
            logger.LogInformation(exception, "The active world of server {ServerId} could not be read.", serverId);
            return empty with { ActiveWorld = null, ListingError = "The server's configuration file could not be read. Try again in a moment." };
        }

        try
        {
            var worlds = await ListAsync(
                context, layout,
                ContainerFileCommands.ListWorlds(layout.WorldMarkerFile, layout.DataDirectory, layout.StagedWorldsDirectory),
                ContainerFileCommands.ParseWorlds, cancellationToken);
            return empty with
            {
                ActiveWorld = activeWorld,
                Worlds = worlds
                    .Where(item => item.Directory == layout.StagedWorldsDirectory ||
                                   item.Directory == layout.DataDirectory && item.Name == activeWorld)
                    .OrderByDescending(item => item.Directory == layout.DataDirectory)
                    .ThenBy(item => item.Name, StringComparer.Ordinal)
                    .Select(item => new ServerWorldDto(item.Name, item.Directory == layout.DataDirectory, item.ModifiedAt))
                    .ToArray()
            };
        }
        catch (DeploymentException exception)
        {
            logger.LogInformation(exception, "Worlds of server {ServerId} could not be listed.", serverId);
            return empty with { ActiveWorld = activeWorld, ListingError = ListingError(exception, "world folders") };
        }
    }

    public async Task<ContentUploadAcceptedDto> UploadWorldAsync(
        Guid ownerUserId,
        Guid serverId,
        string name,
        Stream archive,
        CancellationToken cancellationToken)
    {
        if (!ServerContentNamePolicy.IsValidWorldName(name))
        {
            throw Invalid(
                "world_invalid_name",
                $"World names use 1-{ServerContentNamePolicy.MaxWorldNameLength} letters, digits, '_' or '-' and start with a letter or digit.",
                "name");
        }

        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        capabilities.Require(context, FeatureKeys.WorldManagement);
        RequireIdle(context);
        var adapter = ContentAdapter(context);
        // Where worlds keep their names the operation compares with the
        // configured active world before it stages anything.
        if (Layout(context) is { WorldNameFile: null, ActiveWorld: { } fixedName } && fixedName == name)
        {
            throw Invalid("world_exists", "A world with this name is already the active world.", "name");
        }

        return await UploadAsync(
            ownerUserId,
            context,
            ServerOperationType.ManageWorlds,
            limits.Worlds,
            archive,
            name,
            (_, files, _) => Task.FromResult(adapter.ValidateWorld(context.AdapterConfigurationJson!, files)),
            cancellationToken);
    }

    public async Task<ServerOperationAcceptedDto> ActivateWorldAsync(
        Guid ownerUserId,
        Guid serverId,
        WorldActivationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ServerManagementService.RequireBackupDecision(request.Backup);
        if (!ServerContentNamePolicy.IsValidWorldName(request.Name))
        {
            throw Invalid("world_invalid_name", "The world name is invalid.", "name");
        }

        if (request.PreviousWorldName is not null && !ServerContentNamePolicy.IsValidWorldName(request.PreviousWorldName))
        {
            throw Invalid(
                "world_invalid_name",
                $"The name for the replaced world uses 1-{ServerContentNamePolicy.MaxWorldNameLength} letters, digits, '_' or '-' and starts with a letter or digit.",
                "previousWorldName");
        }

        if (request.PreviousWorldName == request.Name)
        {
            throw Invalid(
                "world_name_conflict",
                "The replaced world needs a name other than the world that replaces it.",
                "previousWorldName");
        }

        if (!request.ConfirmReplace)
        {
            throw Invalid(
                "world_replace_unconfirmed",
                "Confirm that the active world is moved aside and replaced by this world.",
                "confirmReplace");
        }

        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        capabilities.Require(context, FeatureKeys.WorldManagement);
        var restart = request.Restart ?? new ServerRestartOptions();
        ServerRestartValidation.Require(context, restart, capabilities, adapters);
        return await lifecycle.AcceptAsync(
            new ServerOperationCommand(
                ownerUserId,
                serverId,
                ServerOperationType.ManageWorlds,
                request.IdempotencyKey,
                new ServerOperationPayload
                {
                    Action = ContentAction.Activate,
                    Name = request.Name,
                    PreviousName = request.PreviousWorldName,
                    Backup = request.Backup.BackupRequested,
                    Mode = restart.Mode,
                    WarnPlayers = restart.WarnPlayers,
                    WarningMessage = restart.WarningMessage?.Trim() is { Length: > 0 } message ? message : null
                }.Serialize()),
            cancellationToken);
    }

    public async Task<ServerOperationAcceptedDto> DeleteStagedAsync(
        Guid ownerUserId,
        Guid serverId,
        ServerOperationType type,
        StagedContentDeletionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var mods = type switch
        {
            ServerOperationType.ManageMods => true,
            ServerOperationType.ManageWorlds => false,
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        if (!request.ConfirmDelete)
        {
            throw Invalid("delete_unconfirmed", "Confirm that the staged item is deleted permanently.", "confirmDelete");
        }

        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        capabilities.Require(context, mods ? FeatureKeys.ModManagement : FeatureKeys.WorldManagement);
        if (mods
                ? !ServerContentNamePolicy.IsValidModFileName(request.Name, Layout(context)?.ModFileExtension)
                : !ServerContentNamePolicy.IsValidWorldName(request.Name))
        {
            throw Invalid(mods ? "mod_invalid_name" : "world_invalid_name", "The name is invalid.", "name");
        }
        return await lifecycle.AcceptAsync(
            new ServerOperationCommand(
                ownerUserId,
                serverId,
                type,
                request.IdempotencyKey,
                new ServerOperationPayload { Action = ContentAction.Delete, Name = request.Name }.Serialize()),
            cancellationToken);
    }

    private async Task<ContentUploadAcceptedDto> UploadAsync(
        Guid ownerUserId,
        ServerManagementContext context,
        ServerOperationType type,
        PackageLimits contentLimits,
        Stream archive,
        string? name,
        Func<IWorkspaceDirectory, IReadOnlyList<PackageFile>, CancellationToken, Task<ContentValidationResult>> validate,
        CancellationToken cancellationToken)
    {
        if (!archive.CanRead || !archive.CanSeek)
        {
            throw new ArgumentException("The archive stream must be readable and seekable.", nameof(archive));
        }

        var inspection = await archiveReader.InspectAsync(archive, contentLimits, cancellationToken);
        RequireValid("archive_invalid", "The archive is invalid.", inspection.Issues);

        var uploadId = Guid.CreateVersion7();
        ContentValidationResult validation;
        await using (var extracted = await workspaces.CreateAsync(uploadId, PackageConventions.ExtractedPurpose, cancellationToken))
        {
            var extraction = await archiveReader.ExtractAsync(archive, inspection, contentLimits, extracted, cancellationToken);
            RequireValid("archive_invalid", "The archive is invalid.", extraction.Issues);
            validation = await validate(extracted, extraction.Files, cancellationToken);
            RequireValid("content_invalid", "The uploaded content is not compatible with this server.", validation.Issues);
            if (!validation.IsValid)
            {
                throw Invalid("content_empty", "The archive contains no files to upload.", "file");
            }

            // Only accepted files are kept, under the names they get on the
            // server. From here on, a failure or a cancelled request (for
            // example a closed tab) removes the partly written upload; the
            // extracted workspace removes itself when it is disposed.
            try
            {
                var store = await uploads.CreateAsync(uploadId, cancellationToken);
                await using (store)
                {
                    foreach (var file in validation.Files)
                    {
                        await using var input = await extracted.OpenReadAsync(file.SourcePath, cancellationToken);
                        await using var output = await store.CreateAsync(file.TargetName, cancellationToken);
                        await input.CopyToAsync(output, cancellationToken);
                    }
                }
            }
            catch
            {
                await uploads.DeleteAsync(uploadId, CancellationToken.None);
                throw;
            }
        }

        try
        {
            var accepted = await lifecycle.AcceptAsync(
                new ServerOperationCommand(
                    ownerUserId,
                    context.Card.Id,
                    type,
                    null,
                    new ServerOperationPayload
                    {
                        Action = ContentAction.Upload,
                        UploadId = uploadId,
                        Name = name,
                        Files = validation.Files
                            .Select(file => file with { SourcePath = file.TargetName })
                            .ToArray()
                    }.Serialize()),
                cancellationToken);
            return new ContentUploadAcceptedDto(
                accepted,
                type == ServerOperationType.ManageWorlds
                    ? [new ServerContentItemDto(name!, validation.Files.Sum(file => file.SizeBytes), null, $"{validation.Files.Count} files")]
                    : validation.Files.Select(file => new ServerContentItemDto(file.TargetName, file.SizeBytes, null, file.Description)).ToArray(),
                validation.Notes);
        }
        catch
        {
            await uploads.DeleteAsync(uploadId, CancellationToken.None);
            throw;
        }
    }

    private async Task<IReadOnlyList<ContainerFileEntry>> ListAsync(
        ServerManagementContext context,
        ContentLayout layout,
        IReadOnlyList<string> command,
        Func<string, IReadOnlyList<ContainerFileEntry>> parse,
        CancellationToken cancellationToken)
    {
        var card = context.Card;

        // A listing answers a request, so the whole listing (runtime inspection
        // and, for a stopped server, a temporary utility container) gets one
        // bounded deadline. Expiry is reported as a timeout; cancellation by the
        // caller (for example a closed browser tab) still propagates as such.
        // The runtime removes a temporary container in either case.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(options.ContentListingTimeout);
        ContainerCommandResult result;
        try
        {
            result = await strategies.Resolve(card.HostingMode).RunUtilityAsync(
                Reference(context),
                layout.Service,
                command,
                options.ContentListingTimeout,
                deadline.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DeploymentException(DeploymentFailureKind.Timeout, "Listing the server's files timed out.");
        }

        if (result.TimedOut)
        {
            throw new DeploymentException(DeploymentFailureKind.Timeout, "Listing the server's files timed out.");
        }

        // find exits with 1 when a directory does not exist yet; its other output is still valid.
        if (result.ExitCode is not (0 or 1))
        {
            throw new DeploymentException(DeploymentFailureKind.CommandFailed, "The server's files could not be listed.");
        }

        return parse(result.Output);
    }

    // The active world's folder name: what the configuration file names when
    // worlds keep their names (the default until the file sets one), else the
    // fixed name. IOException when the file cannot be read.
    private async Task<string?> ActiveWorldAsync(
        ServerManagementContext context,
        ContentLayout layout,
        CancellationToken cancellationToken)
    {
        if (layout.WorldNameFile is not { } file)
        {
            return layout.ActiveWorld;
        }

        var content = await ServerFileScript.ReadSettingsFileAsync(
            strategies.Resolve(context.Card.HostingMode), Reference(context), file, options.FileCommandTimeout, cancellationToken);
        return content is null ? layout.ActiveWorld : ContentAdapter(context).ReadActiveWorld(content) ?? layout.ActiveWorld;
    }

    private ServerRuntimeReference Reference(ServerManagementContext context) =>
        new(
            context.Card.Id,
            context.Card.HostingMode,
            context.Card.RuntimeId,
            ServerReadiness.From(monitorRegistry.Parse(context.Card.MonitoringConfigurationJson).Configuration));

    private static string ListingError(DeploymentException exception, string what) =>
        exception.Kind == DeploymentFailureKind.Timeout
            ? $"Listing the server's {what} took too long and was stopped. Try again in a moment."
            : $"The server's {what} could not be read. Try again in a moment.";

    private static IReadOnlyList<ServerContentItemDto> Items(IReadOnlyList<ContainerFileEntry> files, string directory) =>
        files
            .Where(file => file.Directory == directory)
            .OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase)
            .Select(file => new ServerContentItemDto(file.Name, file.SizeBytes, file.ModifiedAt, null))
            .ToArray();

    private ContentLayout? Layout(ServerManagementContext context) =>
        context.Adapter is { } adapter && context.AdapterConfigurationJson is { } json &&
        adapters.Find(adapter.Key) is IGameContentAdapter content
            ? content.GetLayout(json)
            : null;

    private IGameContentAdapter ContentAdapter(ServerManagementContext context) =>
        context.Adapter is { } adapter && adapters.Find(adapter.Key) is IGameContentAdapter content
            ? content
            : throw new ServerRequestException(
                ServerRequestFailureKind.Conflict, "feature_unavailable", "Content management is not available for this server.");

    // Uploading while another operation runs would only be rejected after the
    // files were stored; reject it before reading the archive.
    private static void RequireIdle(ServerManagementContext context)
    {
        if (context.Card.LatestOperation?.Status is ServerOperationStatus.Pending or ServerOperationStatus.Running)
        {
            throw new ServerRequestException(
                ServerRequestFailureKind.Conflict,
                "operation_in_progress",
                ServerLifecycleMessages.Rejection("operation_in_progress"));
        }
    }

    private async Task<ServerManagementContext> RequireContextAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken) =>
        await repository.GetContextAsync(ownerUserId, serverId, cancellationToken)
        ?? throw ServerRequestException.NotFound("Server");

    private static ContentUploadLimitsDto Limits(PackageLimits value) =>
        new(value.MaxArchiveBytes, value.MaxTotalUncompressedBytes, value.MaxEntryCount);

    private static void RequireValid(string code, string headline, IReadOnlyList<UploadIssue> issues)
    {
        if (issues.Count == 0)
        {
            return;
        }

        throw new ServerRequestException(
            ServerRequestFailureKind.Validation,
            code,
            issues.Count == 1 ? issues[0].Message : $"{headline} {issues.Count} problems were found.",
            issues.Take(20).Select(issue => new ServerIssue(issue.Code, issue.Message, issue.Path ?? issue.Property)).ToArray());
    }

    private static ServerRequestException Invalid(string code, string message, string property) =>
        new(ServerRequestFailureKind.Validation, code, message, [new ServerIssue(code, message, property)]);
}
