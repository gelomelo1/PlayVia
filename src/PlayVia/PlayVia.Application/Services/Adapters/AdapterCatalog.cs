using PlayVia.Application.Dtos.Adapters;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services.Adapters;

// Stable feature identifiers. Keys are part of version manifests and API
// responses, so they never change once published.
public static class FeatureKeys
{
    public const string PlayerCount = "player-count";
    public const string PlayerList = "player-list";
    public const string Tps = "tps";
    public const string Mspt = "mspt";
    public const string LoadedChunks = "loaded-chunks";
    public const string LoadedEntities = "loaded-entities";
    public const string PlayerHistory = "player-history";
    public const string GracefulShutdown = "graceful-shutdown";
    public const string GameCommands = "game-commands";
    public const string ContainerCommands = "container-cli";
    public const string ManagedConfiguration = "managed-configuration";
    public const string ModManagement = "mod-management";
    public const string WorldManagement = "world-management";
}

// Seed data of the database-backed adapter registry, applied by a migration.
// Rows describe adapters and features; implementations stay in code and are
// matched by key (IGameAdapter). Changing an entry requires a migration.
public static class AdapterCatalog
{
    public const string MinecraftKey = "minecraft";

    public static readonly Guid MinecraftId = Guid.Parse("019a2a00-0000-7000-8000-000000000001");

    private static Guid FeatureId(int number) => Guid.Parse($"019a2a00-0000-7000-8000-0000000001{number:D2}");

    private const string Console =
        "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).";

    public static readonly AdapterCatalogEntry Minecraft = new(
        MinecraftId,
        MinecraftKey,
        "Minecraft: Java Edition",
        "Integrates Minecraft: Java Edition servers. Each capability is a separate feature that a server " +
        "definition version must declare and pass verification for.",
        RegistryStatus.Available,
        "Minecraft: Java Edition dedicated servers. Runtime features are verified for the itzg/minecraft-server image.",
        ["igdb:121"],
        [
            new(FeatureId(1), FeatureKeys.PlayerCount, "Current player count",
                "Online and maximum players reported by the Server List Ping protocol.",
                FeatureCategory.Metrics, RegistryStatus.Available,
                "A minecraft-slp game monitor in the version's monitoring configuration.", "players"),
            new(FeatureId(2), FeatureKeys.PlayerList, "Player list",
                "Names of the players currently online, from the server's list command.",
                FeatureCategory.Players, RegistryStatus.Available, Console),
            new(FeatureId(3), FeatureKeys.Tps, "Server TPS",
                "Ticks per second, derived from the /tick query target rate and average tick time.",
                FeatureCategory.Metrics, RegistryStatus.Available,
                "Minecraft 1.20.3 or newer (the /tick command) and " + Console, "ticks/s"),
            new(FeatureId(4), FeatureKeys.Mspt, "Server MSPT",
                "Average milliseconds per tick reported by /tick query.",
                FeatureCategory.Metrics, RegistryStatus.Available,
                "Minecraft 1.20.3 or newer (the /tick command) and " + Console, "ms"),
            new(FeatureId(5), FeatureKeys.LoadedChunks, "Loaded chunks",
                "Number of chunks currently loaded.",
                FeatureCategory.Metrics, RegistryStatus.ComingSoon,
                "Minecraft commands do not report loaded chunks. A server-side metrics integration is required " +
                "and PlayVia does not provide one yet.", "chunks"),
            new(FeatureId(6), FeatureKeys.LoadedEntities, "Loaded entities",
                "Number of entities in loaded chunks, counted with /execute if entity @e.",
                FeatureCategory.Metrics, RegistryStatus.Available,
                "Minecraft 1.13 or newer (the /execute command) and " + Console, "entities"),
            new(FeatureId(7), FeatureKeys.PlayerHistory, "Player count history",
                "Player counts recorded periodically by PlayVia while the server runs.",
                FeatureCategory.Metrics, RegistryStatus.Available,
                "The player-count feature.", "players"),
            new(FeatureId(8), FeatureKeys.GracefulShutdown, "Graceful shutdown",
                "Stops the server with a save-friendly signal, optionally after an in-game five-minute countdown.",
                FeatureCategory.Lifecycle, RegistryStatus.Available,
                "The itzg/minecraft-server image, which saves the world when it receives a stop signal. " +
                "Countdown warnings also need the game-commands feature."),
            new(FeatureId(9), FeatureKeys.GameCommands, "Game server commands",
                "Runs server console commands through the adapter (not a host or container shell).",
                FeatureCategory.Administration, RegistryStatus.Available, Console),
            new(FeatureId(10), FeatureKeys.ContainerCommands, "Container command line",
                "Direct command access to the server container.",
                FeatureCategory.Administration, RegistryStatus.ComingSoon,
                "Not offered: PlayVia exposes no container or host shell. Use game server commands instead."),
            new(FeatureId(11), FeatureKeys.ManagedConfiguration, "Managed configuration",
                "Changes the version's configuration fields and recreates the container with the same storage.",
                FeatureCategory.Configuration, RegistryStatus.Available,
                "The itzg/minecraft-server image, which rewrites server.properties from its environment on every start."),
            new(FeatureId(12), FeatureKeys.ModManagement, "Mod management",
                "Uploads mods into a staging folder and activates or deactivates them.",
                FeatureCategory.Content, RegistryStatus.Available,
                "A Fabric, Quilt, Forge or NeoForge distribution on the itzg/minecraft-server image."),
            new(FeatureId(13), FeatureKeys.WorldManagement, "World management",
                "Uploads worlds into a staging folder and switches the active world, keeping the previous one.",
                FeatureCategory.Content, RegistryStatus.Available,
                "A single-folder world layout (Vanilla, Fabric, Quilt, Forge or NeoForge) on the itzg/minecraft-server image.")
        ]);

    public static IReadOnlyList<AdapterCatalogEntry> All { get; } = [Minecraft];
}
