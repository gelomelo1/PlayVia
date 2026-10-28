using System.Text.Json;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;
using PlayVia.Domain.Validations;

namespace PlayVia.Application.Services;

// Mod and world operations. Every path is the adapter's trusted layout plus a
// validated name; files are never overwritten (mv -n, existence checks before
// and verification after) and nothing in the server's storage is deleted.
public sealed partial class ServerLifecyclePipeline
{
    private async Task<string?> ManageModsAsync(OperationRun run, CancellationToken cancellationToken)
    {
        var payload = ServerOperationPayload.Parse(run.Execution.PayloadJson);
        var (strategy, reference, observation) = await ValidateExistingAsync(run, cancellationToken);
        var layout = ContentLayoutOf(run.Execution);
        if (layout?.ModsDirectory is not { } mods || layout.StagedModsDirectory is not { } staged)
        {
            throw new LifecycleStepException("feature_unavailable", "This server does not support mod management.");
        }

        var files = new ServerFiles(strategy, reference, layout.Service, options.FileCommandTimeout, cancellationToken);
        if (payload.Action == ContentAction.Upload)
        {
            await EnterAsync(run, ServerOperationStage.ApplyingFileChanges, cancellationToken);
            var names = await StageUploadAsync(payload, async upload =>
            {
                await files.RunAsync(ContainerFileCommands.MakeDirectories(staged), "The staging folder could not be created.");
                var existing = await files.ListFilesAsync(mods, staged);
                var conflict = payload.Files!.FirstOrDefault(file => existing.Any(item => item.Name == file.TargetName));
                if (conflict is not null)
                {
                    throw new LifecycleStepException(
                        "content_conflict",
                        $"A mod named '{conflict.TargetName}' already exists on the server. Nothing was uploaded.");
                }

                foreach (var file in payload.Files!)
                {
                    await strategy.CopyToServiceAsync(
                        reference, layout.Service, upload, file.TargetName,
                        ContainerFileCommands.Combine(staged, file.TargetName), cancellationToken);
                }

                var paths = payload.Files!.Select(file => ContainerFileCommands.Combine(staged, file.TargetName)).ToArray();
                await files.RunAsync(ContainerFileCommands.ChangeOwner(layout.FileOwner, false, paths), "The mod files could not be prepared.");
                var after = await files.ListFilesAsync(staged);
                if (payload.Files!.Any(file => after.All(item => item.Name != file.TargetName)))
                {
                    throw new LifecycleStepException("content_copy_failed", "The mods could not be verified in the staging folder.");
                }

                return payload.Files!.Select(file => file.TargetName).ToArray();
            }, cancellationToken);
            return JsonSerializer.Serialize(new { staged = names }, JsonOptions);
        }

        var name = payload.Name;
        if (!ServerContentNamePolicy.IsValidModFileName(name))
        {
            throw new LifecycleStepException("mod_invalid_name", "The mod file name is invalid.");
        }

        var (from, to) = payload.Action == ContentAction.Activate ? (staged, mods) : (mods, staged);
        var listing = await files.ListFilesAsync(mods, staged);
        if (listing.All(item => item.Directory != from || item.Name != name))
        {
            throw new LifecycleStepException(
                "content_not_found",
                payload.Action == ContentAction.Activate
                    ? $"'{name}' is not in the staging folder."
                    : $"'{name}' is not an active mod.");
        }

        if (listing.Any(item => item.Directory == to && item.Name == name))
        {
            throw new LifecycleStepException(
                "content_conflict",
                $"A file named '{name}' already exists in {to}. Nothing was moved.");
        }

        await BackupIfRequestedAsync(
            run, payload, $"Before {(payload.Action == ContentAction.Activate ? "activating" : "deactivating")} mod {name}", cancellationToken);
        var wasRunning = observation.AnyRunning;
        await StopForChangeAsync(run, strategy, reference, wasRunning, cancellationToken);

        await EnterAsync(run, ServerOperationStage.ApplyingFileChanges, cancellationToken);
        await files.RunAsync(ContainerFileCommands.MakeDirectories(to), "The target folder could not be created.");
        await files.RunAsync(
            ContainerFileCommands.Move(ContainerFileCommands.Combine(from, name!), ContainerFileCommands.Combine(to, name!)),
            "The mod could not be moved.");
        var moved = await files.ListFilesAsync(mods, staged);
        if (moved.All(item => item.Directory != to || item.Name != name) ||
            moved.Any(item => item.Directory == from && item.Name == name))
        {
            throw new LifecycleStepException("content_move_failed", "The mod could not be moved. The server was left stopped.");
        }

        if (wasRunning)
        {
            await StartAndVerifyAsync(run, strategy, reference, cancellationToken);
        }

        return JsonSerializer.Serialize(new { mod = name, active = payload.Action == ContentAction.Activate, restarted = wasRunning }, JsonOptions);
    }

    private async Task<string?> ManageWorldsAsync(OperationRun run, CancellationToken cancellationToken)
    {
        var payload = ServerOperationPayload.Parse(run.Execution.PayloadJson);
        var (strategy, reference, observation) = await ValidateExistingAsync(run, cancellationToken);
        var layout = ContentLayoutOf(run.Execution);
        if (layout?.StagedWorldsDirectory is not { } staged || layout.ActiveWorld is not { } activeName)
        {
            throw new LifecycleStepException("feature_unavailable", "This server does not support world management.");
        }

        var name = payload.Name;
        if (!ServerContentNamePolicy.IsValidWorldName(name))
        {
            throw new LifecycleStepException("world_invalid_name", "The world name is invalid.");
        }

        var files = new ServerFiles(strategy, reference, layout.Service, options.FileCommandTimeout, cancellationToken);
        var target = ContainerFileCommands.Combine(staged, name!);
        if (payload.Action == ContentAction.Upload)
        {
            await EnterAsync(run, ServerOperationStage.ApplyingFileChanges, cancellationToken);
            await StageUploadAsync(payload, async upload =>
            {
                await files.RunAsync(ContainerFileCommands.MakeDirectories(staged), "The staging folder could not be created.");
                if (name == activeName || (await files.ListEntriesAsync(staged)).Any(entry => entry.Name == name))
                {
                    throw new LifecycleStepException(
                        "content_conflict", $"A world named '{name}' already exists on the server. Nothing was uploaded.");
                }

                await strategy.CopyToServiceAsync(reference, layout.Service, upload, ".", target, cancellationToken);
                await files.RunAsync(ContainerFileCommands.ChangeOwner(layout.FileOwner, true, target), "The world files could not be prepared.");
                if ((await files.ListWorldsAsync(staged)).All(item => item.Name != name))
                {
                    throw new LifecycleStepException("content_copy_failed", "The world could not be verified in the staging folder.");
                }

                return new[] { name! };
            }, cancellationToken);
            return JsonSerializer.Serialize(new { staged = name }, JsonOptions);
        }

        if ((await files.ListWorldsAsync(staged)).All(item => item.Name != name))
        {
            throw new LifecycleStepException("content_not_found", $"The world '{name}' is not in the staging folder.");
        }

        await BackupIfRequestedAsync(run, payload, $"Before switching the active world to {name}", cancellationToken);
        var wasRunning = observation.AnyRunning;
        await StopForChangeAsync(run, strategy, reference, wasRunning, cancellationToken);

        await EnterAsync(run, ServerOperationStage.ApplyingFileChanges, cancellationToken);
        var active = ContainerFileCommands.Combine(layout.DataDirectory, activeName);
        var activeExists = (await files.ListEntriesAsync(layout.DataDirectory)).Any(entry => entry.Name == activeName);
        string? archivedName = null;
        if (activeExists)
        {
            // The current world is kept in the staging folder, never deleted.
            archivedName = $"{(activeName.Length > 20 ? activeName[..20] : activeName)}-replaced-{timeProvider.GetUtcNow():yyyyMMddHHmmss}";
            await files.RunAsync(
                ContainerFileCommands.Move(active, ContainerFileCommands.Combine(staged, archivedName)),
                "The active world could not be moved aside. Nothing was changed.");
            if ((await files.ListEntriesAsync(layout.DataDirectory)).Any(entry => entry.Name == activeName))
            {
                throw new LifecycleStepException(
                    "world_switch_failed", "The active world could not be moved aside. Nothing was changed; the server was left stopped.");
            }
        }

        try
        {
            await files.RunAsync(ContainerFileCommands.Move(target, active), "The new world could not be activated.");
            if ((await files.ListWorldsAsync(layout.DataDirectory)).All(item => item.Name != activeName))
            {
                throw new LifecycleStepException("world_switch_failed", "The new world could not be activated.");
            }
        }
        catch (Exception exception) when (exception is LifecycleStepException or DeploymentException && archivedName is not null)
        {
            var restored = false;
            try
            {
                await files.RunAsync(
                    ContainerFileCommands.Move(ContainerFileCommands.Combine(staged, archivedName!), active),
                    "The previous world could not be restored.");
                restored = (await files.ListEntriesAsync(layout.DataDirectory)).Any(entry => entry.Name == activeName);
            }
            catch (Exception restoreException) when (restoreException is LifecycleStepException or DeploymentException)
            {
                logger.LogError(restoreException, "Restoring the previous world of server {ServerId} failed.", run.Execution.ServerInstanceId);
            }

            throw new LifecycleStepException(
                "world_switch_failed",
                restored
                    ? "The new world could not be activated; the previous world was restored. The server was left stopped."
                    : $"The new world could not be activated. The previous world is kept as '{archivedName}' in the staging folder; the server was left stopped.");
        }

        if (wasRunning)
        {
            await StartAndVerifyAsync(run, strategy, reference, cancellationToken);
        }

        return JsonSerializer.Serialize(new { world = name, previousWorld = archivedName, restarted = wasRunning }, JsonOptions);
    }

    // Opens the operation's upload, runs the staging step and always removes
    // the upload afterwards; the staged copy in the server's storage remains.
    private async Task<IReadOnlyList<string>> StageUploadAsync(
        ServerOperationPayload payload,
        Func<IWorkspaceDirectory, Task<IReadOnlyList<string>>> stage,
        CancellationToken cancellationToken)
    {
        if (payload.UploadId is not { } uploadId || payload.Files is not { Count: > 0 })
        {
            throw new LifecycleStepException("upload_missing", "The upload is incomplete. Upload the files again.");
        }

        try
        {
            var upload = await uploads.OpenAsync(uploadId, cancellationToken)
                ?? throw new LifecycleStepException("upload_missing", "The uploaded files are no longer available. Upload them again.");
            await using (upload)
            {
                return await stage(upload);
            }
        }
        finally
        {
            await TryDeleteUploadAsync(uploadId);
        }
    }

    private async Task TryDeleteUploadAsync(Guid uploadId)
    {
        try
        {
            await uploads.DeleteAsync(uploadId, CancellationToken.None);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Upload {UploadId} could not be removed.", uploadId);
        }
    }

    private ContentLayout? ContentLayoutOf(ServerOperationExecution execution) =>
        execution.AdapterConfigurationJson is { } json &&
        Adapters.AdapterConfigurationKey.Of(json) is { } key &&
        adapters.Find(key) is IGameContentAdapter adapter
            ? adapter.GetLayout(json)
            : null;

    // File commands of one operation against the game service's storage.
    private sealed class ServerFiles(
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        string service,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        public async Task<string> RunAsync(IReadOnlyList<string> arguments, string failure, bool allowNotFound = false)
        {
            var result = await strategy.RunUtilityAsync(
                reference, service, arguments, timeout, cancellationToken);
            if (result.TimedOut || result.ExitCode != 0 && !(allowNotFound && result.ExitCode == 1))
            {
                throw new DeploymentException(DeploymentFailureKind.CommandFailed, failure);
            }

            return result.Output;
        }

        public async Task<IReadOnlyList<ContainerFileEntry>> ListFilesAsync(params string[] directories) =>
            ContainerFileCommands.ParseFiles(await RunAsync(
                ContainerFileCommands.ListFiles(directories), "The server's files could not be listed.", allowNotFound: true));

        public async Task<IReadOnlyList<ContainerFileEntry>> ListWorldsAsync(params string[] directories) =>
            ContainerFileCommands.ParseWorlds(await RunAsync(
                ContainerFileCommands.ListWorlds(directories), "The server's worlds could not be listed.", allowNotFound: true));

        public async Task<IReadOnlyList<(char Type, string Name)>> ListEntriesAsync(string directory) =>
            ContainerFileCommands.ParseEntries(await RunAsync(
                ContainerFileCommands.ListEntries(directory), "The server's files could not be listed.", allowNotFound: true));
    }
}
