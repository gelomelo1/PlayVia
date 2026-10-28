using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PlayVia.Application.Services.Adapters.Minecraft;

public enum MinecraftDistribution
{
    Vanilla = 0,
    Paper = 1,
    Purpur = 2,
    Fabric = 3,
    Quilt = 4,
    Forge = 5,
    NeoForge = 6
}

// A Minecraft release number. Snapshots and other labels are not comparable
// and therefore never satisfy a minimum-version requirement.
public readonly partial record struct MinecraftVersion(int Major, int Minor, int Patch) : IComparable<MinecraftVersion>
{
    public const string Latest = "latest";

    [GeneratedRegex(@"^(\d{1,3})\.(\d{1,3})(?:\.(\d{1,3}))?$", RegexOptions.CultureInvariant)]
    private static partial Regex ReleasePattern();

    public static bool TryParse(string? text, out MinecraftVersion version)
    {
        version = default;
        var match = text is null ? null : ReleasePattern().Match(text);
        if (match is not { Success: true })
        {
            return false;
        }

        version = new MinecraftVersion(
            int.Parse(match.Groups[1].Value),
            int.Parse(match.Groups[2].Value),
            match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : 0);
        return true;
    }

    public static bool IsValidLabel(string? text) =>
        string.Equals(text, Latest, StringComparison.OrdinalIgnoreCase) || TryParse(text, out _);

    public int CompareTo(MinecraftVersion other) =>
        (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));

    public override string ToString() => Patch == 0 ? $"{Major}.{Minor}" : $"{Major}.{Minor}.{Patch}";
}

// Directories and file owner of the itzg/minecraft-server data volume.
public sealed record MinecraftLayout(
    string DataDirectory,
    string ModsDirectory,
    string StagedModsDirectory,
    string ActiveWorld,
    string StagedWorldsDirectory,
    string FileOwner);

// Runtime facts verified at upload and persisted as the normalized adapter
// configuration.
public sealed record MinecraftRuntime(
    string Service,
    IReadOnlyList<string> Features,
    // Declared by the definition; verified against the package unless
    // UnverifiedReason explains why that was impossible.
    MinecraftDistribution Distribution,
    string GameVersion,
    string? Image,
    bool IsItzgImage,
    // "rcon-cli" when the console is available; null otherwise.
    string? Console,
    bool HasSlpMonitor,
    MinecraftLayout? Layout,
    // Why the distribution and version could not be verified, if they could not.
    string? UnverifiedReason)
{
    public const string RconCliConsole = "rcon-cli";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public bool HasConsole => Console == RconCliConsole;

    // "--" ends rcon-cli's own option parsing, so a command can never be read
    // as an rcon-cli option such as --host or --password.
    public static IReadOnlyList<string> ConsoleArguments(string command) => [RconCliConsole, "--", command];

    // True when the release is known and at least the given version. "latest"
    // satisfies every requirement because it always resolves to the newest release.
    public bool IsAtLeast(MinecraftVersion minimum) =>
        (string.Equals(GameVersion, MinecraftVersion.Latest, StringComparison.OrdinalIgnoreCase) ||
         MinecraftVersion.TryParse(GameVersion, out var version) && version.CompareTo(minimum) >= 0);

    public string Serialize() =>
        JsonSerializer.Serialize(new NormalizedConfiguration(AdapterCatalog.MinecraftKey, this), JsonOptions);

    public static MinecraftRuntime? Load(string? normalizedConfigurationJson)
    {
        if (string.IsNullOrWhiteSpace(normalizedConfigurationJson))
        {
            return null;
        }

        try
        {
            var configuration = JsonSerializer.Deserialize<NormalizedConfiguration>(normalizedConfigurationJson, JsonOptions);
            return configuration?.Adapter == AdapterCatalog.MinecraftKey ? configuration.Runtime : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record NormalizedConfiguration(string Adapter, MinecraftRuntime Runtime);
}
