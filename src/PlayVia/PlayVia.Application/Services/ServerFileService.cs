using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;
using PlayVia.Domain.Validations;

namespace PlayVia.Application.Services;

// The file manager of a server's persistent storage (its named volumes). A
// platform capability of the hosting runtime, like the container command
// line, so it does not depend on the game adapter; the adapter only names
// files that hold credentials. Every request re-reads the owned server, the
// storage roots come from the runtime (never from the client), every path is
// validated here and confined to its root inside the container, and the
// commands run as the unprivileged file user.
public sealed class ServerFileService(
    IServerManagementRepository repository,
    ServerCapabilityEvaluator capabilities,
    IDeploymentStrategyResolver strategies,
    IGameAdapterRegistry adapters,
    IGameMonitorRegistry monitorRegistry,
    ServerFileOptions options,
    ILogger<ServerFileService> logger) : IServerFileService
{
    public const string CapabilityName = "The file manager";

    // Approximate bytes of one listing record, to bound the listing output.
    private const int ListingBytesPerEntry = 320;

    public async Task<ServerFilesDto> ListAsync(
        Guid ownerUserId,
        Guid serverId,
        string? root,
        string? path,
        CancellationToken cancellationToken)
    {
        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        var capability = capabilities.EvaluateRuntime(context, requiresRunning: false);
        var blocked = ChangesBlockedReason(context);
        if (capability.Availability != FeatureAvailability.Available)
        {
            return new ServerFilesDto(capability, [], null, string.Empty, [], false, false, true, capability.Reason, Limits);
        }

        var directory = RequirePath(path, "path");
        var storage = await GetStorageAsync(context, cancellationToken);
        var roots = Roots(context, storage);
        if (roots.Count == 0)
        {
            return new ServerFilesDto(
                new RuntimeCapabilityDto(FeatureAvailability.Unavailable,
                    "This server's main container has no persistent volumes, so there is no storage to manage."),
                [], null, string.Empty, [], false, storage.Running, true, null, Limits);
        }

        var selected = root is null ? roots[0] : FindRoot(roots, root);
        var result = await RunAsync(
            context, storage, selected, "list", [directory, (options.MaxEntries * ListingBytesPerEntry).ToString(System.Globalization.CultureInfo.InvariantCulture)],
            options.CommandTimeout, null, cancellationToken);
        ServerFileListing listing;
        try
        {
            listing = ServerFileScript.ParseListing(result.Output, directory, options.MaxEntries);
        }
        catch (FormatException exception)
        {
            logger.LogWarning(exception, "The file listing of server {ServerId} could not be read.", serverId);
            throw Failure(ServerRequestFailureKind.Unavailable, "files_unavailable",
                "The file listing could not be read. This container image may lack the tools the file manager needs (sh, find, stat).");
        }

        var entries = listing.Entries
            .Select(entry => entry with { Protected = selected.Hidden.Contains(Physical(listing.PhysicalPath, entry.Name)) })
            .ToArray();
        return new ServerFilesDto(
            capability,
            roots.Select(item => item.Dto).ToArray(),
            selected.Dto.Id,
            directory,
            entries,
            listing.Truncated,
            storage.Running,
            blocked is not null,
            blocked,
            Limits);
    }

    public async Task<ServerTextFileDto> ReadTextAsync(
        Guid ownerUserId,
        Guid serverId,
        string root,
        string path,
        CancellationToken cancellationToken)
    {
        var target = await ResolveAsync(ownerUserId, serverId, root, path, changes: false, cancellationToken);
        var stat = await StatAsync(target, cancellationToken);
        RequireRegularFile(stat);
        if (stat.SizeBytes > options.MaxTextBytes)
        {
            throw Invalid("file_too_large",
                $"The file is larger than {options.MaxTextBytes / 1024} KiB and cannot be edited here. Download it instead.", "path");
        }

        var content = await ReadAllAsync(target, options.MaxTextBytes, cancellationToken);
        var text = ServerFileScript.DecodeText(content)
            ?? throw Invalid("file_not_text", "The file is not UTF-8 text and cannot be edited here. Download it instead.", "path");
        var redaction = target.Root.Redacted.GetValueOrDefault(stat.PhysicalPath);
        return new ServerTextFileDto(
            target.Root.Dto.Id,
            target.Path,
            redaction is null ? text : target.Root.Files!.Redact(redaction, text),
            Version(content),
            content.LongLength,
            redaction is not null,
            redaction is null
                ? null
                : $"{redaction.Reason} Their values are shown as {ProtectedServerFile.RedactedValue}; saving keeps the stored values.");
    }

    public async Task<ServerFileChangeResultDto> SaveTextAsync(
        Guid ownerUserId,
        Guid serverId,
        SaveServerTextFileRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var bytes = Encoding.UTF8.GetBytes(request.Content ?? string.Empty);
        if (bytes.LongLength > options.MaxTextBytes)
        {
            throw Invalid("file_too_large", $"Text files may have at most {options.MaxTextBytes / 1024} KiB.", "content");
        }

        var target = await ResolveAsync(ownerUserId, serverId, request.Root, request.Path, changes: true, cancellationToken);
        var (directory, name) = RequireNamed(target.Path, "path");
        var stat = await TryStatAsync(target, cancellationToken);
        if (request.ExpectedVersion is null && stat is not null)
        {
            throw Conflict("file_exists", "A file or folder with this name already exists.");
        }

        if (request.ExpectedVersion is not null)
        {
            if (stat is null)
            {
                throw Conflict("file_changed", "The file was deleted after you opened it. Reload the folder.");
            }

            RequireRegularFile(stat);
            var stored = await ReadAllAsync(target, options.MaxTextBytes, cancellationToken);
            if (!string.Equals(Version(stored), request.ExpectedVersion, StringComparison.Ordinal))
            {
                throw Conflict("file_changed", "The file was changed after you opened it. Reload it and apply your changes again.");
            }

            if (target.Root.Redacted.GetValueOrDefault(stat.PhysicalPath) is { } redaction &&
                ServerFileScript.DecodeText(stored) is { } storedText)
            {
                bytes = Encoding.UTF8.GetBytes(
                    target.Root.Files!.Restore(redaction, request.Content ?? string.Empty, storedText));
            }
        }

        using var input = new MemoryStream(bytes, writable: false);
        var result = await RunAsync(
            target, "write", [directory, name, request.ExpectedVersion is null ? "0" : "1"], options.CommandTimeout, input, cancellationToken);
        logger.LogInformation("User {UserId} saved a text file in the storage of server {ServerId}.", ownerUserId, serverId);
        return new ServerFileChangeResultDto(
            target.Root.Dto.Id, target.Path, $"Saved {name}.", ServerFileScript.ParseStat(result.Output).SizeBytes);
    }

    public async Task<ServerFileChangeResultDto> UploadAsync(
        Guid ownerUserId,
        Guid serverId,
        string root,
        string directory,
        string fileName,
        Stream content,
        long length,
        bool overwrite,
        CancellationToken cancellationToken)
    {
        if (!ServerFilePathPolicy.IsValidName(fileName))
        {
            throw Invalid("name_invalid", "The file name is invalid.", "fileName");
        }

        if (length > options.MaxUploadBytes)
        {
            throw Invalid("file_too_large", $"Uploads may have at most {options.MaxUploadBytes / (1024 * 1024)} MiB.", "file");
        }

        var target = await ResolveAsync(
            ownerUserId, serverId, root, ServerFilePathPolicy.Combine(RequirePath(directory, "directory"), fileName),
            changes: true, cancellationToken);
        var (parent, name) = RequireNamed(target.Path, "fileName");
        var result = await RunAsync(target, "write", [parent, name, overwrite ? "1" : "0"], options.UploadTimeout, content, cancellationToken);
        var written = ServerFileScript.ParseStat(result.Output);
        if (written.SizeBytes != length)
        {
            throw Failure(ServerRequestFailureKind.Unavailable, "upload_incomplete",
                "The upload did not arrive completely. Try again.");
        }

        logger.LogInformation(
            "User {UserId} uploaded {Bytes} bytes into the storage of server {ServerId}.", ownerUserId, length, serverId);
        return new ServerFileChangeResultDto(target.Root.Dto.Id, target.Path, $"Uploaded {name}.", written.SizeBytes);
    }

    public async Task<ServerFileDownload> OpenDownloadAsync(
        Guid ownerUserId,
        Guid serverId,
        string root,
        string path,
        CancellationToken cancellationToken)
    {
        var target = await ResolveAsync(ownerUserId, serverId, root, path, changes: false, cancellationToken);
        var stat = await StatAsync(target, cancellationToken);
        RequireRegularFile(stat);
        if (stat.SizeBytes > options.MaxDownloadBytes)
        {
            throw Invalid("file_too_large",
                $"Downloads may have at most {options.MaxDownloadBytes / (1024 * 1024)} MiB.", "path");
        }

        var (_, name) = RequireNamed(target.Path, "path");
        if (target.Root.Redacted.GetValueOrDefault(stat.PhysicalPath) is { } redaction)
        {
            // Credentials never leave the server, also not in a download.
            var text = ServerFileScript.DecodeText(await ReadAllAsync(target, options.MaxTextBytes, cancellationToken))
                ?? throw Invalid("file_not_text", "This file holds credentials and cannot be downloaded.", "path");
            return new ServerFileDownload(
                name, new MemoryStream(Encoding.UTF8.GetBytes(target.Root.Files!.Redact(redaction, text))));
        }

        var (directory, file) = RequireNamed(target.Path, "path");
        var stream = await OpenAsync(target, "read", [directory, file], cancellationToken);
        logger.LogInformation("User {UserId} downloaded a file from server {ServerId}.", ownerUserId, serverId);
        return new ServerFileDownload(name, stream);
    }

    public async Task<ServerFileChangeResultDto> CreateDirectoryAsync(
        Guid ownerUserId,
        Guid serverId,
        ServerFilePathRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var target = await ResolveAsync(ownerUserId, serverId, request.Root, request.Path, changes: true, cancellationToken);
        var (directory, name) = RequireNamed(target.Path, "path");
        await RunAsync(target, "mkdir", [directory, name], options.CommandTimeout, null, cancellationToken);
        return new ServerFileChangeResultDto(target.Root.Dto.Id, target.Path, $"Created the folder {name}.");
    }

    public async Task<ServerFileChangeResultDto> MoveAsync(
        Guid ownerUserId,
        Guid serverId,
        MoveServerFileRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var target = await ResolveAsync(ownerUserId, serverId, request.Root, request.From, changes: true, cancellationToken);
        var (fromDirectory, fromName) = RequireNamed(target.Path, "from");
        var (toDirectory, toName) = RequireNamed(RequirePath(request.To, "to"), "to");
        await RunAsync(target, "move", [fromDirectory, fromName, toDirectory, toName], options.CommandTimeout, null, cancellationToken);
        logger.LogInformation("User {UserId} moved an entry in the storage of server {ServerId}.", ownerUserId, serverId);
        var destination = ServerFilePathPolicy.Combine(toDirectory, toName);
        return new ServerFileChangeResultDto(
            target.Root.Dto.Id, destination,
            fromDirectory == toDirectory ? $"Renamed {fromName} to {toName}." : $"Moved {fromName} to /{destination}.");
    }

    public async Task<ServerFileChangeResultDto> DeleteAsync(
        Guid ownerUserId,
        Guid serverId,
        ServerFilePathRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var target = await ResolveAsync(ownerUserId, serverId, request.Root, request.Path, changes: true, cancellationToken);
        var (directory, name) = RequireNamed(target.Path, "path");
        await RunAsync(target, "delete", [directory, name], options.CommandTimeout, null, cancellationToken);
        logger.LogInformation("User {UserId} deleted an entry in the storage of server {ServerId}.", ownerUserId, serverId);
        return new ServerFileChangeResultDto(target.Root.Dto.Id, target.Path, $"Deleted {name}.");
    }

    private ServerFileLimitsDto Limits =>
        new(options.MaxUploadBytes, options.MaxDownloadBytes, options.MaxTextBytes, options.MaxEntries);

    // Files is the game's adapter, which redacts and restores the Redacted files.
    private sealed record StorageRoot(
        ServerFileRootDto Dto,
        IReadOnlySet<string> Hidden,
        IReadOnlyDictionary<string, ProtectedServerFile> Redacted,
        IGameFileAdapter? Files);

    private sealed record FileTarget(
        ServerManagementContext Context,
        ServerStorage Storage,
        StorageRoot Root,
        string Path);

    private async Task<FileTarget> ResolveAsync(
        Guid ownerUserId,
        Guid serverId,
        string? root,
        string? path,
        bool changes,
        CancellationToken cancellationToken)
    {
        var normalized = RequirePath(path, "path");
        if (string.IsNullOrWhiteSpace(root))
        {
            throw Invalid("root_required", "Choose a storage root.", "root");
        }

        var context = await RequireContextAsync(ownerUserId, serverId, cancellationToken);
        capabilities.RequireRuntime(context, requiresRunning: false, CapabilityName);
        if (changes && ChangesBlockedReason(context) is { } blocked)
        {
            throw Conflict("operation_in_progress", blocked);
        }

        var storage = await GetStorageAsync(context, cancellationToken);
        return new FileTarget(context, storage, FindRoot(Roots(context, storage), root), normalized);
    }

    private async Task<ServerStorage> GetStorageAsync(ServerManagementContext context, CancellationToken cancellationToken)
    {
        try
        {
            return await strategies.Resolve(context.Card.HostingMode).GetStorageAsync(Reference(context), cancellationToken);
        }
        catch (DeploymentException exception)
        {
            logger.LogInformation(exception, "The storage of server {ServerId} could not be resolved.", context.Card.Id);
            throw Failure(ServerRequestFailureKind.Unavailable, "files_unavailable",
                exception.Kind == DeploymentFailureKind.Unsupported
                    ? exception.Message
                    : "The server's storage could not be reached. Try again in a moment.");
        }
    }

    // Roots are the named volumes of the main container, identified by their
    // name in the package (the per-server project prefix is removed).
    private IReadOnlyList<StorageRoot> Roots(ServerManagementContext context, ServerStorage storage)
    {
        var prefix = $"playvia-server-{context.Card.Id:N}_";
        var files = context.Adapter is { } adapter && context.AdapterConfigurationJson is { } json &&
                    adapters.Find(adapter.Key) is IGameFileAdapter game &&
                    storage.Service == game.GetService(json)
            ? game
            : null;
        var protectedFiles = files?.GetProtectedFiles(context.AdapterConfigurationJson!) ?? [];
        return storage.Volumes
            .Select(volume =>
            {
                var mount = volume.Path.TrimEnd('/');
                string? Relative(ProtectedServerFile file) =>
                    file.ContainerPath.StartsWith(mount + "/", StringComparison.Ordinal) ? file.ContainerPath[(mount.Length + 1)..] : null;
                return new StorageRoot(
                    new ServerFileRootDto(
                        volume.Volume.StartsWith(prefix, StringComparison.Ordinal) ? volume.Volume[prefix.Length..] : volume.Volume,
                        volume.Path),
                    protectedFiles
                        .Where(file => file.Access == ProtectedFileAccess.Hidden)
                        .Select(Relative).OfType<string>().ToHashSet(StringComparer.Ordinal),
                    protectedFiles
                        .Where(file => file.Access == ProtectedFileAccess.Redacted)
                        .Select(file => (Path: Relative(file), File: file))
                        .Where(item => item.Path is not null)
                        .ToDictionary(item => item.Path!, item => item.File, StringComparer.Ordinal),
                    files);
            })
            .ToArray();
    }

    private static StorageRoot FindRoot(IReadOnlyList<StorageRoot> roots, string id) =>
        roots.FirstOrDefault(item => item.Dto.Id == id)
        ?? throw Failure(ServerRequestFailureKind.NotFound, "root_not_found", "This storage root does not exist for the server.");

    private async Task<ServerFileStat> StatAsync(FileTarget target, CancellationToken cancellationToken) =>
        await TryStatAsync(target, cancellationToken)
        ?? throw Failure(ServerRequestFailureKind.NotFound, "file_not_found", "The file or folder does not exist.");

    private async Task<ServerFileStat?> TryStatAsync(FileTarget target, CancellationToken cancellationToken)
    {
        var (directory, name) = RequireNamed(target.Path, "path");
        var result = await ExecuteAsync(
            target.Context, target.Storage, target.Root, "stat", [directory, name], options.CommandTimeout, null, cancellationToken);
        if (result.ExitCode == 4 && ServerFileScript.FailureCode(result.ErrorOutput) == "not_found")
        {
            return null;
        }

        Ensure(result);
        return ServerFileScript.ParseStat(result.Output);
    }

    private async Task<byte[]> ReadAllAsync(FileTarget target, long maxBytes, CancellationToken cancellationToken)
    {
        var (directory, name) = RequireNamed(target.Path, "path");
        await using var stream = await OpenAsync(target, "read", [directory, name], cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        try
        {
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > maxBytes)
                {
                    throw Invalid("file_too_large", "The file grew beyond the size that can be edited here.", "path");
                }
            }
        }
        catch (IOException exception)
        {
            logger.LogInformation(exception, "Reading a file of server {ServerId} failed.", target.Context.Card.Id);
            throw Failure(ServerRequestFailureKind.Conflict, "file_unreadable", "The file could not be read. It may have been changed or removed.");
        }

        return buffer.ToArray();
    }

    private async Task<Stream> OpenAsync(FileTarget target, string operation, string[] operands, CancellationToken cancellationToken)
    {
        try
        {
            return await strategies.Resolve(target.Context.Card.HostingMode).OpenFileStreamAsync(
                Reference(target.Context),
                target.Storage.Service,
                ServerFileScript.Arguments(operation, target.Root.Dto.ContainerPath, ServerFileScript.ProtectedList(target.Root.Hidden), operands),
                options.User,
                cancellationToken);
        }
        catch (DeploymentException exception)
        {
            logger.LogInformation(exception, "A file of server {ServerId} could not be opened.", target.Context.Card.Id);
            throw Failure(ServerRequestFailureKind.Unavailable, "files_unavailable", "The file could not be opened. Try again in a moment.");
        }
    }

    private Task<Dtos.VersionUploads.ContainerCommandResult> RunAsync(
        FileTarget target,
        string operation,
        string[] operands,
        TimeSpan timeout,
        Stream? input,
        CancellationToken cancellationToken) =>
        RunAsync(target.Context, target.Storage, target.Root, operation, operands, timeout, input, cancellationToken);

    private async Task<Dtos.VersionUploads.ContainerCommandResult> RunAsync(
        ServerManagementContext context,
        ServerStorage storage,
        StorageRoot root,
        string operation,
        string[] operands,
        TimeSpan timeout,
        Stream? input,
        CancellationToken cancellationToken)
    {
        var result = await ExecuteAsync(context, storage, root, operation, operands, timeout, input, cancellationToken);
        Ensure(result);
        return result;
    }

    private async Task<Dtos.VersionUploads.ContainerCommandResult> ExecuteAsync(
        ServerManagementContext context,
        ServerStorage storage,
        StorageRoot root,
        string operation,
        string[] operands,
        TimeSpan timeout,
        Stream? input,
        CancellationToken cancellationToken)
    {
        try
        {
            return await strategies.Resolve(context.Card.HostingMode).RunFileCommandAsync(
                Reference(context),
                storage.Service,
                ServerFileScript.Arguments(operation, root.Dto.ContainerPath, ServerFileScript.ProtectedList(root.Hidden), operands),
                options.User,
                input,
                timeout,
                cancellationToken);
        }
        catch (DeploymentException exception)
        {
            logger.LogInformation(exception, "A file command of server {ServerId} failed.", context.Card.Id);
            throw Failure(ServerRequestFailureKind.Unavailable, "files_unavailable",
                "The server's storage could not be reached. Try again in a moment.");
        }
    }

    private static void Ensure(Dtos.VersionUploads.ContainerCommandResult result)
    {
        if (result.TimedOut)
        {
            throw Failure(ServerRequestFailureKind.Unavailable, "files_timeout", "The file operation took too long and was stopped.");
        }

        if (result.ExitCode == 0)
        {
            return;
        }

        var code = ServerFileScript.FailureCode(result.ErrorOutput);
        var message = ServerFileScript.DescribeFailure(result.ExitCode, result.ErrorOutput);
        throw code switch
        {
            "not_found" or "root_missing" => Failure(ServerRequestFailureKind.NotFound, "file_not_found", message),
            "exists" or "is_directory" or "protected" or "into_itself" => Conflict("file_" + code, message),
            "outside" or "symlink" or "not_a_file" or "not_a_directory" => Invalid("file_" + code, message, "path"),
            _ => Failure(ServerRequestFailureKind.Unavailable, "file_operation_failed", message)
        };
    }

    private static void RequireRegularFile(ServerFileStat stat)
    {
        if (stat.Type != ServerFileType.File)
        {
            throw Invalid(
                "file_not_a_file",
                stat.Type == ServerFileType.SymbolicLink
                    ? "PlayVia does not open symbolic links."
                    : "Only regular files can be opened.",
                "path");
        }
    }

    private static string RequirePath(string? path, string property) =>
        ServerFilePathPolicy.TryNormalize(path, out var normalized)
            ? normalized
            : throw Invalid("path_invalid",
                "The path is invalid. Use names separated by '/', without '..', control characters or a leading '/'.", property);

    private static (string Directory, string Name) RequireNamed(string path, string property) =>
        path.Length > 0
            ? ServerFilePathPolicy.Split(path)
            : throw Invalid("path_invalid", "The storage root itself cannot be changed.", property);

    private static string Physical(string directory, string name) =>
        directory.Length == 0 ? name : directory + "/" + name;

    private static string Version(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    // Lifecycle operations move and replace files (worlds, mods, configuration).
    private static string? ChangesBlockedReason(ServerManagementContext context) =>
        context.Card.LatestOperation is { Status: ServerOperationStatus.Pending or ServerOperationStatus.Running }
            ? "An operation on this server is in progress. Files can be changed again when it has finished."
            : null;

    private ServerRuntimeReference Reference(ServerManagementContext context) =>
        new(
            context.Card.Id,
            context.Card.HostingMode,
            context.Card.RuntimeId,
            ServerReadiness.From(monitorRegistry.Parse(context.Card.MonitoringConfigurationJson).Configuration));

    private async Task<ServerManagementContext> RequireContextAsync(
        Guid ownerUserId,
        Guid serverId,
        CancellationToken cancellationToken) =>
        await repository.GetContextAsync(ownerUserId, serverId, cancellationToken)
        ?? throw ServerRequestException.NotFound("Server");

    private static ServerRequestException Invalid(string code, string message, string property) =>
        new(ServerRequestFailureKind.Validation, code, message, [new ServerIssue(code, message, property)]);

    private static ServerRequestException Conflict(string code, string message) =>
        new(ServerRequestFailureKind.Conflict, code, message);

    private static ServerRequestException Failure(ServerRequestFailureKind kind, string code, string message) =>
        new(kind, code, message);
}
