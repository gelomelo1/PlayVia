using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Services;
using PlayVia.Application.Services.Adapters.Minecraft;
using PlayVia.Domain.Validations;

namespace PlayVia.Tests;

// Shared code knows no game: names, world folders, output formatting, MOTD
// and administration rules, and protected files all come from the game's
// adapter. "Another game" below is a made-up game with .pak mods and plain
// world folders.
public sealed class GameNeutralSharedCodeTests
{
    [Theory]
    [InlineData("castle-mod.pak", ".pak", true)]
    [InlineData("castle-mod.jar", ".pak", false)]
    [InlineData(".pak", ".pak", false)]
    [InlineData("../evil.pak", ".pak", false)]
    [InlineData("any-safe-name", null, true)]
    [InlineData("mods/evil", null, false)]
    [InlineData("name.pak", "pak", false)]
    public void ModFileNamesFollowTheGamesExtension(string name, string? extension, bool valid) =>
        Assert.Equal(valid, ServerContentNamePolicy.IsValidModFileName(name, extension));

    [Fact]
    public void WorldsAreFoldersWithTheGamesMarkerFileOrPlainFolders()
    {
        var marked = ContainerFileCommands.ListWorlds("level.dat", "/data", "/data/staged");
        Assert.Equal(["find", "/data", "/data/staged", "-mindepth", "2", "-maxdepth", "2", "-type", "f", "-name", "level.dat"],
            marked.Take(11));

        var folders = ContainerFileCommands.ListWorlds(null, "/saves");
        Assert.Equal(["find", "/saves", "-mindepth", "1", "-maxdepth", "1", "-type", "d", "-printf", ContainerFileCommands.FolderFormat], folders);
        // Both formats parse to the same world entries.
        var world = Assert.Single(ContainerFileCommands.ParseWorlds("/saves/island\t1700000000\n"));
        Assert.Equal(("/saves", "island"), (world.Directory, world.Name));
    }

    [Fact]
    public void OutputKeepsTextUnlessTheGameDefinesFormattingCodes()
    {
        var minecraft = new MinecraftAdapter(TimeProvider.System);

        Assert.Equal("§aReady § 100%", ConsoleOutputSanitizer.Sanitize("§aReady § 100%\u001b[0m", 100));
        Assert.Equal("Ready 100%", ConsoleOutputSanitizer.Sanitize("§aReady §r100%\u001b[0m", 100, minecraft));
    }

    [Fact]
    public void TheMinecraftAdapterDefinesItsOwnRules()
    {
        var minecraft = new MinecraftAdapter(TimeProvider.System);

        var rules = minecraft.GetAdministrationRules("{}");
        Assert.Equal((16, 200), (rules.MaxPlayerNameLength, rules.MaxMessageLength));
        Assert.Contains("letters, digits or '_'", rules.PlayerNameHint);

        var file = new ProtectedServerFile("/data/server.properties", ProtectedFileAccess.Redacted, ["rcon.password"], "secret");
        var redacted = minecraft.Redact(file, "motd=Hi\nrcon.password=secret\n");
        Assert.Equal($"motd=Hi\nrcon.password={ProtectedServerFile.RedactedValue}\n", redacted);
        Assert.Equal("motd=Bye\nrcon.password=secret\n", minecraft.Restore(file, redacted.Replace("Hi", "Bye"), "motd=Hi\nrcon.password=secret\n"));
    }
}
