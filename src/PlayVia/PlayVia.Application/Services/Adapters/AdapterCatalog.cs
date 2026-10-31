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
    public const string GameCommands = "game-commands";
    public const string PlayerKick = "player-kick";
    public const string ServerPassword = "server-password";
    public const string Whitelist = "whitelist";
    public const string Motd = "motd";
    public const string ServerLogs = "server-logs";
    public const string PlayerMessages = "player-messages";
    public const string MaxPlayers = "max-players";
    public const string Operators = "operators";
    public const string WorldManagement = "world-management";
    public const string ModManagement = "mod-management";
    public const string ManagedConfiguration = "managed-configuration";
    public const string GracefulShutdown = "graceful-shutdown";
}

// Seed data of the database-backed adapter registry, applied by a migration.
// Rows describe adapters and features; implementations stay in code and are
// matched by key (IGameAdapter). Changing an entry requires a migration.
//
// The container command line is not an adapter feature: it is a platform
// capability of the hosting runtime and does not depend on the game.
public static class AdapterCatalog
{
    public const string MinecraftKey = "minecraft";

    public static readonly Guid MinecraftId = Guid.Parse("019a2a00-0000-7000-8000-000000000001");

    // Number 10 (the former container-cli feature) is retired and never reused.
    private static Guid FeatureId(int number) => Guid.Parse($"019a2a00-0000-7000-8000-0000000001{number:D2}");

    // RCON stays inside the container: the image generates its password and
    // its rcon-cli uses it; PlayVia never stores or transmits it.
    private const string Rcon =
        "RCON to be enabled and configured for this server: PlayVia uses the rcon-cli RCON console of the " +
        "itzg/minecraft-server image, so ENABLE_RCON must not be false.";

    private const string Console = "Requires " + Rcon;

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
                FeatureCategory.Metrics, FeatureKind.Query, 10, RegistryStatus.Available,
                "A minecraft-slp game monitor in the version's monitoring configuration.", "players"),
            new(FeatureId(2), FeatureKeys.PlayerList, "Player list",
                "Names of the players currently online, from the server's list command.",
                FeatureCategory.Players, FeatureKind.Query, 20, RegistryStatus.Available, Console),
            new(FeatureId(3), FeatureKeys.Tps, "Server TPS",
                "Ticks per second, derived from the /tick query target rate and average tick time.",
                FeatureCategory.Metrics, FeatureKind.Query, 30, RegistryStatus.Available,
                Console + " Minecraft 1.20.3 or newer (the /tick command).", "ticks/s"),
            new(FeatureId(4), FeatureKeys.Mspt, "Server MSPT",
                "Average milliseconds per tick reported by /tick query.",
                FeatureCategory.Metrics, FeatureKind.Query, 40, RegistryStatus.Available,
                Console + " Minecraft 1.20.3 or newer (the /tick command).", "ms"),
            new(FeatureId(6), FeatureKeys.LoadedEntities, "Loaded entities",
                "Number of entities in loaded chunks of all worlds, counted with /execute if entity @e.",
                FeatureCategory.Metrics, FeatureKind.Query, 50, RegistryStatus.Available,
                "Loaded entities requires " + Rcon + " Minecraft 1.13 or newer (the /execute command).", "entities"),
            new(FeatureId(5), FeatureKeys.LoadedChunks, "Loaded chunks",
                "Number of chunks currently loaded in all worlds, reported by /paper chunkinfo.",
                FeatureCategory.Metrics, FeatureKind.Query, 60, RegistryStatus.Available,
                "Loaded chunks requires " + Rcon + " Only Paper reports loaded chunks (/paper chunkinfo, verified on Paper " +
                "26.x); Vanilla, Fabric, Quilt, Forge and NeoForge have no command for it, and Purpur is not verified.", "chunks"),
            new(FeatureId(7), FeatureKeys.PlayerHistory, "Player count history",
                "Player counts recorded periodically by PlayVia while the server runs.",
                FeatureCategory.Metrics, FeatureKind.Query, 70, RegistryStatus.Available,
                "The player-count feature.", "players"),
            new(FeatureId(9), FeatureKeys.GameCommands, "Game server console",
                "Runs server console commands through the adapter (not a host or container shell).",
                FeatureCategory.Administration, FeatureKind.Console, 100, RegistryStatus.Available, Console),
            new(FeatureId(14), FeatureKeys.PlayerKick, "Kick players",
                "Disconnects an online player with a message shown to that player.",
                FeatureCategory.Players, FeatureKind.Management, 200, RegistryStatus.Available, Console),
            new(FeatureId(15), FeatureKeys.ServerPassword, "Server password",
                "Sets or removes the password players need to join.",
                FeatureCategory.Administration, FeatureKind.Management, 210, RegistryStatus.Available,
                "Minecraft: Java Edition servers have no join password, so the Minecraft adapter cannot implement " +
                "this feature. Use the whitelist to restrict who can join."),
            new(FeatureId(16), FeatureKeys.Whitelist, "Whitelist",
                "Lists, adds and removes whitelisted players and turns whitelist enforcement on or off.",
                FeatureCategory.Players, FeatureKind.Management, 220, RegistryStatus.Available, Console),
            new(FeatureId(17), FeatureKeys.Motd, "Message of the day",
                "Changes the message shown in the multiplayer server list.",
                FeatureCategory.Configuration, FeatureKind.Management, 230, RegistryStatus.Available,
                "server.properties in the itzg/minecraft-server image's data volume, and a package that does not set MOTD " +
                "(or CUSTOM_SERVER_PROPERTIES) in the environment. Minecraft has no command that changes the MOTD of a " +
                "running server, so only the motd entry of server.properties is changed and the server is restarted."),
            new(FeatureId(18), FeatureKeys.ServerLogs, "Server log",
                "Shows the latest lines of the game server's log.",
                FeatureCategory.Administration, FeatureKind.Management, 240, RegistryStatus.Available,
                "The itzg/minecraft-server image, which writes the game log to the container output."),
            new(FeatureId(19), FeatureKeys.PlayerMessages, "Send messages",
                "Broadcasts a message to every player or sends a private message to one player.",
                FeatureCategory.Players, FeatureKind.Management, 250, RegistryStatus.Available, Console),
            new(FeatureId(20), FeatureKeys.MaxPlayers, "Maximum player count",
                "Changes how many players may be online at the same time.",
                FeatureCategory.Configuration, FeatureKind.Management, 260, RegistryStatus.Available,
                "Minecraft reads max-players from server.properties at startup and has no console command to change " +
                "it, so the Minecraft adapter does not implement it. Change it on the Config tab if the server " +
                "definition exposes it."),
            new(FeatureId(21), FeatureKeys.Operators, "Operators",
                "Lists server operators and grants or revokes operator permissions.",
                FeatureCategory.Administration, FeatureKind.Management, 270, RegistryStatus.Available,
                Console + " The operator list is read from ops.json in the image's data folder."),
            new(FeatureId(13), FeatureKeys.WorldManagement, "World management",
                "Uploads worlds into a staging folder and switches the active world, keeping the previous one.",
                FeatureCategory.Content, FeatureKind.Management, 280, RegistryStatus.Available,
                "A single-folder world layout (Vanilla, Fabric, Quilt, Forge or NeoForge) on the itzg/minecraft-server image."),
            new(FeatureId(12), FeatureKeys.ModManagement, "Mod management",
                "Uploads mods into a staging folder and activates or deactivates them.",
                FeatureCategory.Content, FeatureKind.Management, 290, RegistryStatus.Available,
                "A Fabric, Quilt, Forge or NeoForge distribution on the itzg/minecraft-server image."),
            new(FeatureId(11), FeatureKeys.ManagedConfiguration, "Managed configuration",
                "Changes the version's configuration fields and recreates the container with the same storage.",
                FeatureCategory.Configuration, FeatureKind.Management, 300, RegistryStatus.Available,
                "The itzg/minecraft-server image, which rewrites server.properties from its environment on every start."),
            new(FeatureId(8), FeatureKeys.GracefulShutdown, "Graceful shutdown",
                "Stops the server with a save-friendly signal, optionally after an in-game five-minute countdown.",
                FeatureCategory.Lifecycle, FeatureKind.Management, 310, RegistryStatus.Available,
                "The itzg/minecraft-server image, which saves the world when it receives a stop signal. " +
                "Countdown warnings also need the game server console feature.")
        ]);

    public static IReadOnlyList<AdapterCatalogEntry> All { get; } = [Minecraft];

    // The retired registry row of the container command line.
    public static readonly Guid RetiredContainerCommandsFeatureId = FeatureId(10);
}
