using System.Text;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Exceptions;
using PlayVia.Application.Services;
using PlayVia.Domain.Enums;
using PlayVia.Domain.Validations;
using static PlayVia.Tests.ServerManagementTests;

namespace PlayVia.Tests;

// The file manager with the real services and the real container script,
// which runs on a local folder standing in for the server's /data volume.
// Escapes (traversal, absolute paths, symbolic links) are rejected by the
// service or by the script's physical-path confinement.
public sealed class ServerFileManagerTests : IAsyncLifetime
{
    private static readonly Guid Owner = ServerLifecycleHost.Owner;

    private readonly string storage = Path.Combine(Path.GetTempPath(), "playvia-files-" + Guid.NewGuid().ToString("N"));
    private readonly string outside = Path.Combine(Path.GetTempPath(), "playvia-outside-" + Guid.NewGuid().ToString("N"));
    private Minecraft server = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Path.Combine(storage, "world", "region"));
        Directory.CreateDirectory(outside);
        await File.WriteAllTextAsync(Path.Combine(outside, "secret.txt"), "host secret");
        await File.WriteAllTextAsync(Path.Combine(storage, "ops.json"), "[]");
        await File.WriteAllTextAsync(Path.Combine(storage, "world", "level.dat"), "level");
        await File.WriteAllTextAsync(Path.Combine(storage, ".rcon-cli.env"), "password=hunter2");
        await File.WriteAllTextAsync(Path.Combine(storage, "server.properties"),
            "#Minecraft server properties\nmotd=Hello\nrcon.password=hunter2\nmax-players=20\n");
        server = await CreateAsync();
        server.Runtime.LocalStorage = storage;
    }

    public async Task DisposeAsync()
    {
        await server.DisposeAsync();
        Directory.Delete(storage, recursive: true);
        Directory.Delete(outside, recursive: true);
    }

    private Task<T> FilesAsync<T>(Func<Application.Interfaces.IServerFileService, Task<T>> action) => server.FilesAsync(action);

    private async Task<ServerRequestException> RejectedAsync<T>(Func<Application.Interfaces.IServerFileService, Task<T>> action) =>
        await Assert.ThrowsAsync<ServerRequestException>(() => FilesAsync(action));

    [Fact]
    public async Task ListingShowsThePersistentVolumeAndNavigatesFolders()
    {
        var root = await FilesAsync(service => service.ListAsync(Owner, server.ServerId, null, null, default));

        Assert.Equal(FeatureAvailability.Available, root.Capability.Availability);
        var volume = Assert.Single(root.Roots);
        Assert.Equal("/data", volume.ContainerPath);
        Assert.Equal("data", volume.Id);
        Assert.Equal("", root.Path);
        // Folders first, then files; protected credential files are marked.
        Assert.Equal(["world", ".rcon-cli.env", "ops.json", "server.properties"], root.Entries.Select(entry => entry.Name));
        Assert.Equal(ServerFileType.Directory, root.Entries[0].Type);
        Assert.True(root.Entries.Single(entry => entry.Name == ".rcon-cli.env").Protected);
        Assert.False(root.Entries.Single(entry => entry.Name == "server.properties").Protected);
        Assert.Equal(2, root.Entries.Single(entry => entry.Name == "ops.json").SizeBytes);
        Assert.NotNull(root.Entries.Single(entry => entry.Name == "ops.json").ModifiedAt);
        Assert.True(root.ServerRunning);
        Assert.False(root.ChangesBlocked);

        var world = await FilesAsync(service => service.ListAsync(Owner, server.ServerId, "data", "world", default));
        Assert.Equal(["region", "level.dat"], world.Entries.Select(entry => entry.Name));
        Assert.Equal("world/level.dat", world.Entries[1].Path);

        // Commands run as the unprivileged file user in the running container.
        Assert.All(server.Runtime.FileCommands, command =>
        {
            Assert.Equal("1000:1000", command.User);
            Assert.True(command.Running);
            Assert.Equal(["/bin/sh", "-c", ServerFileScript.Script, ServerFileScript.ProgramName], command.Arguments.Take(4));
        });
    }

    [Theory]
    [InlineData("../etc")]
    [InlineData("/etc/passwd")]
    [InlineData("world/../../etc")]
    [InlineData("world/./region")]
    [InlineData("world//region")]
    [InlineData("world\\region")]
    [InlineData("world/\0")]
    [InlineData("world/\u001b[2J")]
    [InlineData("world/")]
    public async Task PathsThatCouldEscapeAreRejectedBeforeAnythingRuns(string path)
    {
        var exception = await RejectedAsync(service => service.ListAsync(Owner, server.ServerId, "data", path, default));
        Assert.Equal("path_invalid", exception.ErrorCode);
        var download = await RejectedAsync(service => service.OpenDownloadAsync(Owner, server.ServerId, "data", path, default));
        Assert.Equal("path_invalid", download.ErrorCode);
        var move = await RejectedAsync(service => service.MoveAsync(Owner, server.ServerId, new MoveServerFileRequest("data", "ops.json", path), default));
        Assert.Equal("path_invalid", move.ErrorCode);
        Assert.Empty(server.Runtime.FileCommands);
    }

    [Fact]
    public async Task ClientsCannotChooseRootsServersOrContainers()
    {
        var root = await RejectedAsync(service => service.ListAsync(Owner, server.ServerId, "/", "", default));
        Assert.Equal("root_not_found", root.ErrorCode);
        var volume = await RejectedAsync(service => service.ListAsync(Owner, server.ServerId, $"playvia-server-{Guid.NewGuid():N}_data", "", default));
        Assert.Equal("root_not_found", volume.ErrorCode);

        // Another user's server behaves exactly like a missing one.
        var foreign = await RejectedAsync(service => service.ListAsync(ServerLifecycleHost.OtherOwner, server.ServerId, null, null, default));
        Assert.Equal("server_not_found", foreign.ErrorCode);
        var missing = await RejectedAsync(service => service.ReadTextAsync(Owner, Guid.NewGuid(), "data", "ops.json", default));
        Assert.Equal("server_not_found", missing.ErrorCode);
    }

    [Fact]
    public async Task SymbolicLinksCannotLeadOutsideTheVolume()
    {
        File.CreateSymbolicLink(Path.Combine(storage, "escape"), outside);
        File.CreateSymbolicLink(Path.Combine(storage, "secret-link"), Path.Combine(outside, "secret.txt"));
        File.CreateSymbolicLink(Path.Combine(storage, "inner"), Path.Combine(storage, "world"));

        var listing = await FilesAsync(service => service.ListAsync(Owner, server.ServerId, "data", "", default));
        var escape = listing.Entries.Single(entry => entry.Name == "escape");
        Assert.Equal(ServerFileType.SymbolicLink, escape.Type);

        // A directory link that leaves the root is never entered.
        var outsideDirectory = await RejectedAsync(service => service.ListAsync(Owner, server.ServerId, "data", "escape", default));
        Assert.Equal("file_outside", outsideDirectory.ErrorCode);
        var throughLink = await RejectedAsync(service => service.ReadTextAsync(Owner, server.ServerId, "data", "escape/secret.txt", default));
        Assert.Equal("file_outside", throughLink.ErrorCode);
        var writeThroughLink = await RejectedAsync(service => service.SaveTextAsync(
            Owner, server.ServerId, new SaveServerTextFileRequest("data", "escape/new.txt", "x", null), default));
        Assert.Equal("file_outside", writeThroughLink.ErrorCode);
        Assert.False(File.Exists(Path.Combine(outside, "new.txt")));

        // File links are not followed for reads or downloads.
        var linkedFile = await RejectedAsync(service => service.OpenDownloadAsync(Owner, server.ServerId, "data", "secret-link", default));
        Assert.Equal("file_not_a_file", linkedFile.ErrorCode);

        // A directory link that stays inside the volume works.
        var inner = await FilesAsync(service => service.ListAsync(Owner, server.ServerId, "data", "inner", default));
        Assert.Contains(inner.Entries, entry => entry.Name == "level.dat");

        // Deleting a link removes the link, never its target.
        await FilesAsync(service => service.DeleteAsync(Owner, server.ServerId, new ServerFilePathRequest("data", "escape"), default));
        Assert.True(File.Exists(Path.Combine(outside, "secret.txt")));
    }

    [Fact]
    public async Task FilesAreUploadedDownloadedAndEditedWithConflictDetection()
    {
        var content = Encoding.UTF8.GetBytes("difficulty=hard\n");
        using (var upload = new MemoryStream(content))
        {
            var uploaded = await FilesAsync(service => service.UploadAsync(
                Owner, server.ServerId, "data", "world", "settings.txt", upload, content.Length, overwrite: false, default));
            Assert.Equal("world/settings.txt", uploaded.Path);
            Assert.Equal(content.Length, uploaded.SizeBytes);
        }

        Assert.Equal("difficulty=hard\n", await File.ReadAllTextAsync(Path.Combine(storage, "world", "settings.txt")));
        using (var again = new MemoryStream(content))
        {
            var exists = await RejectedAsync(service => service.UploadAsync(
                Owner, server.ServerId, "data", "world", "settings.txt", again, content.Length, overwrite: false, default));
            Assert.Equal("file_exists", exists.ErrorCode);
        }

        await using (var download = await FilesAsync(service => service.OpenDownloadAsync(Owner, server.ServerId, "data", "world/settings.txt", default)))
        {
            Assert.Equal("settings.txt", download.FileName);
            using var reader = new StreamReader(download.Content);
            Assert.Equal("difficulty=hard\n", await reader.ReadToEndAsync());
        }

        var text = await FilesAsync(service => service.ReadTextAsync(Owner, server.ServerId, "data", "world/settings.txt", default));
        Assert.Equal("difficulty=hard\n", text.Content);
        Assert.False(text.Redacted);
        var saved = await FilesAsync(service => service.SaveTextAsync(
            Owner, server.ServerId, new SaveServerTextFileRequest("data", "world/settings.txt", "difficulty=easy\n", text.Version), default));
        Assert.Equal("Saved settings.txt.", saved.Message);
        Assert.Equal("difficulty=easy\n", await File.ReadAllTextAsync(Path.Combine(storage, "world", "settings.txt")));

        // Saving over a version that changed meanwhile is a conflict, not an overwrite.
        var stale = await RejectedAsync(service => service.SaveTextAsync(
            Owner, server.ServerId, new SaveServerTextFileRequest("data", "world/settings.txt", "difficulty=peaceful\n", text.Version), default));
        Assert.Equal("file_changed", stale.ErrorCode);
        Assert.Equal("difficulty=easy\n", await File.ReadAllTextAsync(Path.Combine(storage, "world", "settings.txt")));

        // Binary files are offered for download only.
        await File.WriteAllBytesAsync(Path.Combine(storage, "world", "region", "r.0.0.mca"), [0, 1, 2, 0xff]);
        var binary = await RejectedAsync(service => service.ReadTextAsync(Owner, server.ServerId, "data", "world/region/r.0.0.mca", default));
        Assert.Equal("file_not_text", binary.ErrorCode);
    }

    [Fact]
    public async Task FoldersAreCreatedRenamedMovedAndDeleted()
    {
        await FilesAsync(service => service.CreateDirectoryAsync(Owner, server.ServerId, new ServerFilePathRequest("data", "backups"), default));
        Assert.True(Directory.Exists(Path.Combine(storage, "backups")));
        var duplicate = await RejectedAsync(service => service.CreateDirectoryAsync(Owner, server.ServerId, new ServerFilePathRequest("data", "backups"), default));
        Assert.Equal("file_exists", duplicate.ErrorCode);

        var renamed = await FilesAsync(service => service.MoveAsync(Owner, server.ServerId, new MoveServerFileRequest("data", "ops.json", "ops.old.json"), default));
        Assert.Equal("Renamed ops.json to ops.old.json.", renamed.Message);
        var moved = await FilesAsync(service => service.MoveAsync(Owner, server.ServerId, new MoveServerFileRequest("data", "ops.old.json", "backups/ops.json"), default));
        Assert.Equal("backups/ops.json", moved.Path);
        Assert.True(File.Exists(Path.Combine(storage, "backups", "ops.json")));

        // Moves never overwrite, and a folder cannot move into itself.
        var overwrite = await RejectedAsync(service => service.MoveAsync(Owner, server.ServerId, new MoveServerFileRequest("data", "server.properties", "backups/ops.json"), default));
        Assert.Equal("file_exists", overwrite.ErrorCode);
        var intoItself = await RejectedAsync(service => service.MoveAsync(Owner, server.ServerId, new MoveServerFileRequest("data", "world", "world/region/world"), default));
        Assert.Equal("file_into_itself", intoItself.ErrorCode);

        await FilesAsync(service => service.DeleteAsync(Owner, server.ServerId, new ServerFilePathRequest("data", "backups"), default));
        Assert.False(Directory.Exists(Path.Combine(storage, "backups")));
        var gone = await RejectedAsync(service => service.DeleteAsync(Owner, server.ServerId, new ServerFilePathRequest("data", "backups"), default));
        Assert.Equal("file_not_found", gone.ErrorCode);
        var root = await RejectedAsync(service => service.DeleteAsync(Owner, server.ServerId, new ServerFilePathRequest("data", ""), default));
        Assert.Equal("path_invalid", root.ErrorCode);
    }

    [Fact]
    public async Task CredentialsAreProtectedAndRedacted()
    {
        // rcon-cli's credential file is neither read, downloaded, moved nor deleted.
        Assert.Equal("file_protected", (await RejectedAsync(service => service.ReadTextAsync(Owner, server.ServerId, "data", ".rcon-cli.env", default))).ErrorCode);
        Assert.Equal("file_protected", (await RejectedAsync(service => service.OpenDownloadAsync(Owner, server.ServerId, "data", ".rcon-cli.env", default))).ErrorCode);
        Assert.Equal("file_protected", (await RejectedAsync(service => service.DeleteAsync(Owner, server.ServerId, new ServerFilePathRequest("data", ".rcon-cli.env"), default))).ErrorCode);
        Assert.Equal("file_protected", (await RejectedAsync(service => service.MoveAsync(Owner, server.ServerId, new MoveServerFileRequest("data", ".rcon-cli.env", "x.env"), default))).ErrorCode);
        Assert.True(File.Exists(Path.Combine(storage, ".rcon-cli.env")));

        // server.properties is editable with the RCON password redacted, also in downloads.
        var properties = await FilesAsync(service => service.ReadTextAsync(Owner, server.ServerId, "data", "server.properties", default));
        Assert.True(properties.Redacted);
        Assert.DoesNotContain("hunter2", properties.Content);
        Assert.Contains("rcon.password=********", properties.Content);
        await using (var download = await FilesAsync(service => service.OpenDownloadAsync(Owner, server.ServerId, "data", "server.properties", default)))
        {
            using var reader = new StreamReader(download.Content);
            Assert.DoesNotContain("hunter2", await reader.ReadToEndAsync());
        }

        // Saving keeps the stored password where the placeholder was left.
        await FilesAsync(service => service.SaveTextAsync(Owner, server.ServerId, new SaveServerTextFileRequest(
            "data", "server.properties", properties.Content.Replace("max-players=20", "max-players=30"), properties.Version), default));
        Assert.Equal(
            "#Minecraft server properties\nmotd=Hello\nrcon.password=hunter2\nmax-players=30\n",
            await File.ReadAllTextAsync(Path.Combine(storage, "server.properties")));
    }

    [Fact]
    public async Task LimitsAndRunningOperationsAreEnforced()
    {
        await using var limited = await CreateAsync(settings: new Dictionary<string, string?>
        {
            ["ServerFiles:MaxUploadBytes"] = "10",
            ["ServerFiles:MaxTextBytes"] = "1024"
        });
        limited.Runtime.LocalStorage = storage;
        using (var upload = new MemoryStream(new byte[11]))
        {
            var tooLarge = await Assert.ThrowsAsync<ServerRequestException>(() => limited.FilesAsync(service => service.UploadAsync(
                Owner, limited.ServerId, "data", "", "big.bin", upload, 11, false, default)));
            Assert.Equal("file_too_large", tooLarge.ErrorCode);
        }

        await File.WriteAllTextAsync(Path.Combine(storage, "large.txt"), new string('x', 2048));
        var largeText = await Assert.ThrowsAsync<ServerRequestException>(() => limited.FilesAsync(service => service.ReadTextAsync(
            Owner, limited.ServerId, "data", "large.txt", default)));
        Assert.Equal("file_too_large", largeText.ErrorCode);
        Assert.DoesNotContain(limited.Runtime.FileCommands, command => command.Arguments[4] == "write");

        // While a lifecycle operation runs, changes are refused but reading still works.
        var pending = await server.ManageAsync(service => service.RequestShutdownAsync(
            Owner, server.ServerId, ServerOperationType.Restart, new ServerShutdownRequest(), default));
        var listing = await FilesAsync(service => service.ListAsync(Owner, server.ServerId, null, null, default));
        Assert.True(listing.ChangesBlocked);
        var blocked = await RejectedAsync(service => service.DeleteAsync(Owner, server.ServerId, new ServerFilePathRequest("data", "ops.json"), default));
        Assert.Equal("operation_in_progress", blocked.ErrorCode);
        await server.Host.ExecuteAsync(pending.OperationId);
    }

    [Fact]
    public async Task AStoppedServerIsManagedThroughATemporaryContainer()
    {
        await using var stopped = await CreateAsync(running: false);
        stopped.Runtime.LocalStorage = storage;
        var listing = await stopped.FilesAsync(service => service.ListAsync(Owner, stopped.ServerId, null, null, default));
        Assert.False(listing.ServerRunning);
        Assert.Contains(listing.Entries, entry => entry.Name == "world");
        Assert.All(stopped.Runtime.FileCommands, command => Assert.False(command.Running));
    }

    [Theory]
    [InlineData("world", true)]
    [InlineData("level.dat", true)]
    [InlineData("name with spaces.txt", true)]
    [InlineData(".hidden", true)]
    [InlineData("Ünïcødé", true)]
    [InlineData("", false)]
    [InlineData(".", false)]
    [InlineData("..", false)]
    [InlineData("a/b", false)]
    [InlineData("a\\b", false)]
    [InlineData("tab\there", false)]
    [InlineData("line\nbreak", false)]
    [InlineData("rtl‮override", false)]
    [InlineData("   ", false)]
    public void NamesAreSingleSafeSegments(string name, bool valid) =>
        Assert.Equal(valid, ServerFilePathPolicy.IsValidName(name));
}
