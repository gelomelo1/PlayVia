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
    // Every game's catalog entry; one line per game adapter.
    public static IReadOnlyList<AdapterCatalogEntry> All { get; } = [Minecraft.MinecraftCatalog.Entry];

    // The retired registry row of the container command line (Minecraft
    // feature number 10), never reused.
    public static readonly Guid RetiredContainerCommandsFeatureId = Guid.Parse("019a2a00-0000-7000-8000-000000000110");
}
