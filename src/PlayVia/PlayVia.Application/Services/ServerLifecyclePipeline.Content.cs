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
// and verification after). Only staged items the owner deletes explicitly
// are removed (and a configuration file PlayVia itself created, when undoing
// a switch); active mods and the active world are never deleted.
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

        var files = new ServerFiles(strategy, reference, layout.Service, layout.WorldMarkerFile, options.FileCommandTimeout, cancellationToken);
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
        if (!ServerContentNamePolicy.IsValidModFileName(name, layout.ModFileExtension))
        {
            throw new LifecycleStepException("mod_invalid_name", "The mod file name is invalid.");
        }

        if (payload.Action == ContentAction.Delete)
        {
            // Only the staging folder: an active mod must be deactivated first.
            await EnterAsync(run, ServerOperationStage.ApplyingFileChanges, cancellationToken);
            if ((await files.ListFilesAsync(staged)).All(item => item.Name != name))
            {
                throw new LifecycleStepException(
                    "content_not_found",
                    (await files.ListFilesAsync(mods)).Any(item => item.Name == name)
                        ? $"'{name}' is an active mod. Deactivate it before deleting it."
                        : $"'{name}' is not in the staging folder.");
            }

            await files.RunAsync(
                ContainerFileCommands.Remove(ContainerFileCommands.Combine(staged, name!), recursive: false),
                "The mod could not be deleted.");
            if ((await files.ListFilesAsync(staged)).Any(item => item.Name == name))
            {
                throw new LifecycleStepException("content_delete_failed", $"'{name}' could not be deleted.");
            }

            return JsonSerializer.Serialize(new { deleted = name }, JsonOptions);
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

        var wasRunning = observation.AnyRunning;
        await WarnBeforeChangeAsync(run, strategy, reference, wasRunning, cancellationToken);
        await BackupIfRequestedAsync(
            run, payload, $"Before {(payload.Action == ContentAction.Activate ? "activating" : "deactivating")} mod {name}", cancellationToken);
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

    // Worlds keep their names. When the layout names a configuration file for
    // the active world (WorldNameFile), the active world is the data folder
    // that file names: activating a world moves it into the data folder under
    // its own name and changes only that entry. Otherwise the package fixes
    // the folder name and the activated world is stored under it. Either way
    // the replaced world is kept in the staging folder under the name the
    // owner chose (its own name by default), never deleted or overwritten.
    private async Task<string?> ManageWorldsAsync(OperationRun run, CancellationToken cancellationToken)
    {
        var payload = ServerOperationPayload.Parse(run.Execution.PayloadJson);
        var (strategy, reference, observation) = await ValidateExistingAsync(run, cancellationToken);
        var (adapter, layout) = ContentOf(run.Execution);
        if (layout?.StagedWorldsDirectory is not { } staged || layout.ActiveWorld is not { } fixedName)
        {
            throw new LifecycleStepException("feature_unavailable", "This server does not support world management.");
        }

        var name = payload.Name;
        if (!ServerContentNamePolicy.IsValidWorldName(name))
        {
            throw new LifecycleStepException("world_invalid_name", "The world name is invalid.");
        }

        var files = new ServerFiles(strategy, reference, layout.Service, layout.WorldMarkerFile, options.FileCommandTimeout, cancellationToken);
        var settings = layout.WorldNameFile;
        var settingsContent = settings is null ? null : await ReadSettingsFileAsync(strategy, reference, settings, cancellationToken);
        var activeName = settingsContent is null ? fixedName : adapter!.ReadActiveWorld(settingsContent) ?? fixedName;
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

        if (payload.Action == ContentAction.Delete)
        {
            // Only a staged world; the active world is never deleted.
            await EnterAsync(run, ServerOperationStage.ApplyingFileChanges, cancellationToken);
            if ((await files.ListEntriesAsync(staged)).All(entry => entry.Type != 'd' || entry.Name != name))
            {
                throw new LifecycleStepException("content_not_found", $"The world '{name}' is not in the staging folder.");
            }

            await files.RunAsync(ContainerFileCommands.Remove(target, recursive: true), "The world could not be deleted.");
            if ((await files.ListEntriesAsync(staged)).Any(entry => entry.Name == name))
            {
                throw new LifecycleStepException("content_delete_failed", $"The world '{name}' could not be deleted.");
            }

            return JsonSerializer.Serialize(new { deleted = name }, JsonOptions);
        }

        // Everything that could conflict is checked before the server is stopped.
        if (!ServerContentNamePolicy.IsValidWorldName(activeName))
        {
            throw new LifecycleStepException(
                "world_invalid_name",
                $"{settings!.FileName} names the active world '{Shorten(activeName)}', which is not a world name PlayVia can manage " +
                "(letters, digits, '_' or '-'). Nothing was changed.");
        }

        var keepAs = payload.PreviousName ?? activeName;
        if (!ServerContentNamePolicy.IsValidWorldName(keepAs))
        {
            throw new LifecycleStepException("world_invalid_name", "The name for the replaced world is invalid. Nothing was changed.");
        }

        if ((await files.ListWorldsAsync(staged)).All(item => item.Name != name))
        {
            throw new LifecycleStepException("content_not_found", $"The world '{name}' is not in the staging folder.");
        }

        // The activated world keeps its name unless the package fixes the folder name.
        var activeFolder = settings is null ? fixedName : name!;
        var dataEntries = await files.ListEntriesAsync(layout.DataDirectory);
        var activeExists = dataEntries.Any(entry => entry.Name == activeName);
        if (activeExists && (await files.ListEntriesAsync(staged)).Any(entry => entry.Name == keepAs))
        {
            throw new LifecycleStepException(
                "content_conflict",
                $"The staging folder already contains '{keepAs}'. Choose another name to keep the world '{activeName}' under. Nothing was changed.");
        }

        if (activeFolder != activeName && dataEntries.Any(entry => entry.Name == activeFolder))
        {
            throw new LifecycleStepException(
                "content_conflict",
                $"The data folder already contains '{activeFolder}', which is not the active world. Move or rename it first. Nothing was changed.");
        }

        var wasRunning = observation.AnyRunning;
        await WarnBeforeChangeAsync(run, strategy, reference, wasRunning, cancellationToken);
        await BackupIfRequestedAsync(run, payload, $"Before switching the active world to {name}", cancellationToken);
        await StopForChangeAsync(run, strategy, reference, wasRunning, cancellationToken);

        await EnterAsync(run, ServerOperationStage.ApplyingFileChanges, cancellationToken);
        var active = ContainerFileCommands.Combine(layout.DataDirectory, activeName);
        var activated = ContainerFileCommands.Combine(layout.DataDirectory, activeFolder);
        var kept = ContainerFileCommands.Combine(staged, keepAs);
        string? keptName = null;
        if (activeExists)
        {
            await files.RunAsync(
                ContainerFileCommands.Move(active, kept),
                "The active world could not be moved aside. Nothing was changed.");
            if ((await files.ListEntriesAsync(layout.DataDirectory)).Any(entry => entry.Name == activeName))
            {
                throw new LifecycleStepException(
                    "world_switch_failed", "The active world could not be moved aside. Nothing was changed; the server was left stopped.");
            }

            keptName = keepAs;
        }

        var moved = false;
        var settingsWritten = false;
        try
        {
            await files.RunAsync(ContainerFileCommands.Move(target, activated), "The new world could not be activated.");
            moved = true;
            if ((await files.ListWorldsAsync(layout.DataDirectory)).All(item => item.Name != activeFolder))
            {
                throw new LifecycleStepException("world_switch_failed", "The new world could not be activated.");
            }

            if (settings is not null)
            {
                // Only the active world's entry changes; the rest of the file stays as it was.
                settingsWritten = true;
                await WriteSettingsFileAsync(
                    strategy, reference, settings, adapter!.WriteActiveWorld(settingsContent ?? string.Empty, name!), cancellationToken);
                var written = await ReadSettingsFileAsync(strategy, reference, settings, cancellationToken);
                if (written is null || adapter.ReadActiveWorld(written) != name)
                {
                    throw new LifecycleStepException(
                        "world_switch_failed", $"The new world's name could not be verified in {settings.FileName}.");
                }
            }
        }
        catch (Exception exception) when (exception is LifecycleStepException or DeploymentException)
        {
            var restored = await RestoreWorldsAsync(
                run, files, strategy, reference, settings, settingsContent, settingsWritten,
                moved ? (activated, target) : null, keptName is null ? null : (kept, active), cancellationToken);
            throw new LifecycleStepException(
                "world_switch_failed",
                restored
                    ? "The new world could not be activated; the previous world was restored. The server was left stopped."
                    : keptName is null
                        ? "The new world could not be activated. The server was left stopped."
                        : $"The new world could not be activated. The previous world is kept as '{keptName}' in the staging folder; the server was left stopped.");
        }

        if (wasRunning)
        {
            await StartAndVerifyAsync(run, strategy, reference, cancellationToken);
            if (settings is not null &&
                await ReadSettingsFileAsync(strategy, reference, settings, cancellationToken) is var started &&
                (started is null || adapter!.ReadActiveWorld(started) != name))
            {
                throw new LifecycleStepException(
                    "world_switch_failed",
                    $"The server started, but {settings.FileName} no longer names the world '{name}'. Its image may overwrite the file on start.");
            }
        }

        if (activeFolder != name)
        {
            run.Notes.Add(
                $"This server's package fixes the world folder name, so '{name}' is stored as '{activeFolder}' while it is active.");
        }

        return JsonSerializer.Serialize(
            new { world = name, folder = activeFolder, previousWorld = keptName, restarted = wasRunning }, JsonOptions);
    }

    // Undoes a failed switch in reverse order: the configuration entry, the
    // new world and the previous world. True when the previous state is back.
    private async Task<bool> RestoreWorldsAsync(
        OperationRun run,
        ServerFiles files,
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        ServerSettingsFile? settings,
        string? settingsContent,
        bool settingsWritten,
        (string From, string To)? newWorld,
        (string From, string To)? previousWorld,
        CancellationToken cancellationToken)
    {
        try
        {
            // Writes are atomic (a temporary file is renamed), so a failed
            // write left the file as it was; only a changed file is restored.
            if (settings is not null && settingsWritten &&
                await ReadSettingsFileAsync(strategy, reference, settings, cancellationToken) != settingsContent)
            {
                if (settingsContent is null)
                {
                    await files.RunFileScriptAsync(settings, "delete", "The configuration file could not be restored.", string.Empty, settings.FileName);
                }
                else
                {
                    await WriteSettingsFileAsync(strategy, reference, settings, settingsContent, cancellationToken);
                }
            }

            if (newWorld is { } back)
            {
                await files.RunAsync(ContainerFileCommands.Move(back.From, back.To), "The new world could not be moved back.");
            }

            if (previousWorld is { } restore)
            {
                await files.RunAsync(ContainerFileCommands.Move(restore.From, restore.To), "The previous world could not be restored.");
                return (await files.ListEntriesAsync(restore.To[..restore.To.LastIndexOf('/')]))
                    .Any(entry => entry.Name == restore.To[(restore.To.LastIndexOf('/') + 1)..]);
            }

            return true;
        }
        catch (Exception exception) when (exception is LifecycleStepException or DeploymentException)
        {
            logger.LogError(exception, "Restoring the worlds of server {ServerId} failed.", run.Execution.ServerInstanceId);
            return false;
        }
    }

    private static string Shorten(string value) => value.Length <= 48 ? value : value[..48] + "...";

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

    private ContentLayout? ContentLayoutOf(ServerOperationExecution execution) => ContentOf(execution).Layout;

    private (IGameContentAdapter? Adapter, ContentLayout? Layout) ContentOf(ServerOperationExecution execution) =>
        execution.AdapterConfigurationJson is { } json &&
        Adapters.AdapterConfigurationKey.Of(json) is { } key &&
        adapters.Find(key) is IGameContentAdapter adapter
            ? (adapter, adapter.GetLayout(json))
            : (null, null);

    // File commands of one operation against the game service's storage.
    private sealed class ServerFiles(
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        string service,
        string? worldMarkerFile,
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
                ContainerFileCommands.ListWorlds(worldMarkerFile, directories), "The server's worlds could not be listed.", allowNotFound: true));

        // One operation of the file manager's fixed script on a configuration file.
        public async Task RunFileScriptAsync(ServerSettingsFile file, string operation, string failure, params string[] operands)
        {
            var result = await strategy.RunFileCommandAsync(
                reference, file.Service,
                ServerFileScript.Arguments(operation, file.Directory, ServerFileScript.ProtectedList([]), operands),
                file.FileUser, null, timeout, cancellationToken);
            if (result.TimedOut || result.ExitCode != 0)
            {
                throw new DeploymentException(DeploymentFailureKind.CommandFailed, failure);
            }
        }

        public async Task<IReadOnlyList<(char Type, string Name)>> ListEntriesAsync(string directory) =>
            ContainerFileCommands.ParseEntries(await RunAsync(
                ContainerFileCommands.ListEntries(directory), "The server's files could not be listed.", allowNotFound: true));
    }
}
