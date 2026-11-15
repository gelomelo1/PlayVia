using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Services;
using PlayVia.Application.Services.Adapters.Minecraft;
using PlayVia.Application.Validations;
using PlayVia.Domain.Validations;
using PlayVia.Infrastructure.Workspaces;

namespace PlayVia.Tests;

public sealed class MinecraftAdapterTests
{
    [Fact]
    public void ParsesThePlayerListAndKeepsOnlyValidNames()
    {
        var list = MinecraftConsoleParser.ParseList("There are 2 of a max of 20 players online: Steve, §cAlex, bad name!");

        Assert.NotNull(list);
        Assert.Equal(2, list.Online);
        Assert.Equal(20, list.Max);
        Assert.Equal(["Steve", "Alex", "bad"], list.Names);

        var empty = MinecraftConsoleParser.ParseList("There are 0 of a max of 20 players online: ");
        Assert.Empty(empty!.Names);
        Assert.Null(MinecraftConsoleParser.ParseList("Unknown command"));
    }

    [Fact]
    public void DerivesTpsFromTickQueryWithoutInventingValues()
    {
        var healthy = MinecraftConsoleParser.ParseTickQuery(
            "The game is running normally\nTarget tick rate: 20.0 per second.\nAverage time per tick: 3.2ms (Target: 50.0ms)");
        Assert.Equal(3.2, healthy!.AverageTickMilliseconds);
        Assert.Equal(20, healthy.TicksPerSecond);

        // A slow server ticks less often than its target.
        var lagging = MinecraftConsoleParser.ParseTickQuery(
            "Target tick rate: 20.0 per second.\nAverage time per tick: 80.0ms (Target: 50.0ms)");
        Assert.Equal(12.5, lagging!.TicksPerSecond);

        Assert.Equal(0, MinecraftConsoleParser.ParseTickQuery("The game is frozen")!.TicksPerSecond);
        Assert.Null(MinecraftConsoleParser.ParseTickQuery("Unknown or incomplete command"));
        Assert.Null(MinecraftConsoleParser.ParseTickQuery("Target tick rate: 20.0 per second.")!.TicksPerSecond);
    }

    [Theory]
    [InlineData("Test passed, count: 42", 42)]
    [InlineData("Test failed", 0)]
    [InlineData("Unknown command", null)]
    public void ParsesTheEntityCount(string output, int? expected) =>
        Assert.Equal(expected, MinecraftConsoleParser.ParseEntityCount(output));

    [Theory]
    [InlineData("say hello", "say hello", null)]
    [InlineData("/time set day", "time set day", null)]
    [InlineData("stop", null, "command_reserved")]
    [InlineData("minecraft:stop", null, "command_reserved")]
    [InlineData("  ", null, "command_required")]
    [InlineData("say hi\nstop", null, "command_invalid")]
    [InlineData("--password x", null, "command_invalid")]
    public void GameCommandsAreSingleLineAndKeepLifecycleCommandsOut(string command, string? normalized, string? code)
    {
        var result = GameCommandPolicy.Validate(command);
        Assert.Equal(normalized, result.Command);
        Assert.Equal(code, result.Code);
        Assert.Equal("command_too_long", GameCommandPolicy.Validate("say " + new string('a', 300)).Code);
    }

    [Fact]
    public void ConsoleArgumentsEndOptionParsingBeforeTheCommand()
    {
        var plan = new MinecraftAdapter(TimeProvider.System).PlanCommand("{}", "say --host evil");
        Assert.Equal(["rcon-cli", "--", "say --host evil"], plan.Arguments);
    }

    [Fact]
    public void FileCommandsAndListingsUseFixedArguments()
    {
        Assert.Equal(["mv", "-n", "-T", "--", "/data/a.jar", "/data/mods/a.jar"],
            ContainerFileCommands.Move("/data/a.jar", "/data/mods/a.jar"));
        var files = ContainerFileCommands.ParseFiles("/data/mods\tsodium.jar\t1024\t1700000000.25\ngarbage\n");
        var file = Assert.Single(files);
        Assert.Equal(("/data/mods", "sodium.jar", 1024L), (file.Directory, file.Name, file.SizeBytes!.Value));
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1700000000250), file.ModifiedAt);

        var world = Assert.Single(ContainerFileCommands.ParseWorlds("/data/playvia_worlds/castle\t1700000000\n"));
        Assert.Equal(("/data/playvia_worlds", "castle"), (world.Directory, world.Name));
    }

    [Theory]
    [InlineData("sodium-fabric-0.5.jar", true)]
    [InlineData("../evil.jar", false)]
    [InlineData("mods/evil.jar", false)]
    [InlineData("evil.sh", false)]
    [InlineData(".hidden.jar", false)]
    public void ModFileNamesAreSinglePathSegments(string name, bool valid) =>
        Assert.Equal(valid, ServerContentNamePolicy.IsValidModFileName(name, MinecraftAdapter.ModFileExtension));

    private static byte[] Jar(params (string Path, string Content)[] entries)
    {
        using var stream = ZipBuilder.Create(entries);
        return stream.ToArray();
    }

    private static async Task<ContentValidationResultHolder> ValidateModsAsync(
        MinecraftDistribution distribution,
        params (string Path, byte[] Content)[] files)
    {
        var root = Path.Combine(Path.GetTempPath(), "playvia-mods-" + Guid.NewGuid().ToString("N"));
        await using var workspace = new LocalWorkspaceDirectory(Guid.NewGuid(), root);
        foreach (var (path, content) in files)
        {
            await using var output = await workspace.CreateAsync(path, default);
            await output.WriteAsync(content);
        }

        var result = await MinecraftModInspector.ValidateAsync(
            distribution,
            workspace,
            files.Select(file => new PackageFile(file.Path, file.Content.Length)).ToArray(),
            default);
        return new ContentValidationResultHolder(result);
    }

    private sealed record ContentValidationResultHolder(Application.Dtos.Adapters.ContentValidationResult Result);

    [Fact]
    public async Task ModsMustMatchTheServersLoader()
    {
        var fabricMod = Jar(("fabric.mod.json", """{"id":"sodium","version":"0.5.8","depends":{"minecraft":">=1.21"}}"""));
        var forgeMod = Jar(("META-INF/mods.toml", "modLoaderVersion=\"[47,)\"\n[[mods]]\nmodId=\"jei\"\nversion=\"15.2\"\n"));

        var accepted = (await ValidateModsAsync(MinecraftDistribution.Fabric, ("sodium.jar", fabricMod))).Result;
        Assert.True(accepted.IsValid);
        Assert.Equal("sodium 0.5.8 (declares Minecraft >=1.21)", Assert.Single(accepted.Files).Description);
        Assert.NotEmpty(accepted.Notes);

        var wrongLoader = (await ValidateModsAsync(MinecraftDistribution.Fabric, ("jei.jar", forgeMod))).Result;
        Assert.Equal("mod_incompatible", Assert.Single(wrongLoader.Issues).Code);

        // Quilt also loads Fabric mods.
        Assert.True((await ValidateModsAsync(MinecraftDistribution.Quilt, ("sodium.jar", fabricMod))).Result.IsValid);
        Assert.True((await ValidateModsAsync(MinecraftDistribution.Forge, ("jei.jar", forgeMod))).Result.IsValid);
    }

    [Fact]
    public async Task InvalidModArchivesAreRejectedWithoutAcceptingAnyFile()
    {
        var fabricMod = Jar(("fabric.mod.json", """{"id":"a","version":"1"}"""));
        var result = (await ValidateModsAsync(
            MinecraftDistribution.Fabric,
            ("good.jar", fabricMod),
            ("notazip.jar", "plain text"u8.ToArray()),
            ("empty.jar", Jar(("readme.txt", "no metadata"))),
            ("nested/inner.jar", fabricMod),
            ("script.sh", "echo hi"u8.ToArray()))).Result;

        Assert.False(result.IsValid);
        Assert.Empty(result.Files);
        Assert.Equal(
            ["mod_invalid", "mod_invalid_name", "mod_unexpected_path", "mod_unrecognized"],
            result.Issues.Select(issue => issue.Code).Order());

        var vanilla = (await ValidateModsAsync(MinecraftDistribution.Vanilla, ("good.jar", fabricMod))).Result;
        Assert.Equal("mods_unsupported", Assert.Single(vanilla.Issues).Code);
    }

    [Fact]
    public void WorldsNeedExactlyOneLevelFileInsideOneFolder()
    {
        var nested = MinecraftWorldInspector.Validate(
        [
            new PackageFile("castle/level.dat", 10),
            new PackageFile("castle/region/r.0.0.mca", 100),
            new PackageFile("castle/session.lock", 1)
        ]);
        Assert.True(nested.IsValid);
        Assert.Equal(["level.dat", "region/r.0.0.mca"], nested.Files.Select(file => file.TargetName));

        Assert.True(MinecraftWorldInspector.Validate([new PackageFile("level.dat", 10)]).IsValid);

        Assert.Equal("world_structure_invalid",
            Assert.Single(MinecraftWorldInspector.Validate([new PackageFile("region/r.0.0.mca", 1)]).Issues).Code);
        Assert.Equal("world_structure_invalid",
            Assert.Single(MinecraftWorldInspector.Validate([new PackageFile("a/level.dat", 1), new PackageFile("b/level.dat", 1)]).Issues).Code);
        Assert.Equal("world_structure_invalid",
            Assert.Single(MinecraftWorldInspector.Validate([new PackageFile("a/b/level.dat", 1)]).Issues).Code);

        var unsafeWorld = MinecraftWorldInspector.Validate(
        [
            new PackageFile("w/level.dat", 1),
            new PackageFile("w/datapacks/evil.jar", 1),
            new PackageFile("other/readme.txt", 1)
        ]);
        Assert.Empty(unsafeWorld.Files);
        Assert.Equal(["world_forbidden_file", "world_unexpected_file"], unsafeWorld.Issues.Select(issue => issue.Code).Order());
    }
}
