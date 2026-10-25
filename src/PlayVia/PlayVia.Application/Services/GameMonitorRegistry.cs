using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

// The registered game monitor adapters, and the parser of a version's
// MonitoringConfigurationJson. Only registered adapter types are accepted.
public sealed partial class GameMonitorRegistry : IGameMonitorRegistry
{
    public const int MaxConfigurationBytes = 16 * 1024;

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceNamePattern();

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, IGameMonitor> monitors;

    public GameMonitorRegistry(IEnumerable<IGameMonitor> monitors)
    {
        this.monitors = new Dictionary<string, IGameMonitor>(StringComparer.Ordinal);
        foreach (var monitor in monitors)
        {
            if (!this.monitors.TryAdd(monitor.Type, monitor))
            {
                throw new InvalidOperationException($"The game monitor type '{monitor.Type}' is registered twice.");
            }
        }
    }

    public IGameMonitor? Find(string type) =>
        monitors.GetValueOrDefault(type);

    public MonitoringConfigurationParseResult Parse(string? monitoringConfigurationJson)
    {
        if (string.IsNullOrWhiteSpace(monitoringConfigurationJson))
        {
            return new MonitoringConfigurationParseResult(null, []);
        }

        if (Encoding.UTF8.GetByteCount(monitoringConfigurationJson) > MaxConfigurationBytes)
        {
            return Invalid($"The monitoring configuration exceeds the {MaxConfigurationBytes} byte limit.", "monitoring");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(monitoringConfigurationJson);
        }
        catch (JsonException)
        {
            return Invalid("The monitoring configuration is not valid JSON.", "monitoring");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Invalid("The monitoring configuration must be a JSON object.", "monitoring");
            }

            var issues = new List<ServerIssue>();
            foreach (var property in root.EnumerateObject().Where(item => item.Name != "game"))
            {
                issues.Add(Issue($"The monitoring configuration property '{Shorten(property.Name)}' is not supported.", $"monitoring.{Shorten(property.Name)}"));
            }

            GameMonitorConfiguration? game = null;
            if (root.TryGetProperty("game", out var gameElement) && gameElement.ValueKind != JsonValueKind.Null)
            {
                game = ParseGame(gameElement, issues);
            }

            return issues.Count == 0
                ? new MonitoringConfigurationParseResult(new MonitoringConfiguration(game), [])
                : new MonitoringConfigurationParseResult(null, issues);
        }
    }

    // Normalized JSON of a valid configuration.
    public static string Serialize(MonitoringConfiguration configuration) =>
        JsonSerializer.Serialize(
            new
            {
                game = configuration.Game is { } game
                    ? new
                    {
                        type = game.Type,
                        service = game.Service,
                        port = game.Port,
                        settings = game.Settings.ValueKind == JsonValueKind.Undefined
                            ? (JsonElement?)null
                            : game.Settings
                    }
                    : null
            },
            JsonOptions);

    private GameMonitorConfiguration? ParseGame(JsonElement element, List<ServerIssue> issues)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            issues.Add(Issue("The game monitor configuration must be a JSON object.", "monitoring.game"));
            return null;
        }

        var type = element.TryGetProperty("type", out var typeElement) && typeElement.ValueKind == JsonValueKind.String
            ? typeElement.GetString()!
            : null;
        var monitor = type is null ? null : Find(type);
        if (monitor is null)
        {
            issues.Add(Issue(
                type is null
                    ? "The game monitor type is required."
                    : $"The game monitor type '{Shorten(type)}' is not supported. Supported types: {string.Join(", ", monitors.Keys.Order(StringComparer.Ordinal))}.",
                "monitoring.game.type"));
        }

        var service = element.TryGetProperty("service", out var serviceElement) && serviceElement.ValueKind == JsonValueKind.String
            ? serviceElement.GetString()!
            : null;
        if (service is null || !ServiceNamePattern().IsMatch(service))
        {
            issues.Add(Issue("The game monitor service must name a Compose service.", "monitoring.game.service"));
        }

        var port = 0;
        if (!element.TryGetProperty("port", out var portElement) ||
            !portElement.TryGetInt32(out port) || port is < 1 or > 65535)
        {
            issues.Add(Issue("The game monitor port must be a container port between 1 and 65535.", "monitoring.game.port"));
        }

        var settings = default(JsonElement);
        if (element.TryGetProperty("settings", out var settingsElement) && settingsElement.ValueKind != JsonValueKind.Null)
        {
            if (settingsElement.ValueKind != JsonValueKind.Object)
            {
                issues.Add(Issue("The game monitor settings must be a JSON object.", "monitoring.game.settings"));
            }
            else
            {
                settings = settingsElement.Clone();
            }
        }

        foreach (var property in element.EnumerateObject()
                     .Where(item => item.Name is not ("type" or "service" or "port" or "settings")))
        {
            issues.Add(Issue($"The game monitor property '{Shorten(property.Name)}' is not supported.", $"monitoring.game.{Shorten(property.Name)}"));
        }

        if (monitor is not null)
        {
            issues.AddRange(monitor.ValidateSettings(settings));
        }

        return issues.Count == 0 ? new GameMonitorConfiguration(type!, service!, port, settings) : null;
    }

    private static MonitoringConfigurationParseResult Invalid(string message, string property) =>
        new(null, [Issue(message, property)]);

    private static ServerIssue Issue(string message, string property) =>
        new("monitoring_configuration_invalid", message, property);

    private static string Shorten(string value) =>
        value.Length <= 64 ? value : value[..64] + "...";
}
