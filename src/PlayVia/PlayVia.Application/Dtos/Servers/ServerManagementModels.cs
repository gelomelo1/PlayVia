using System.Text.Json;
using System.Text.Json.Serialization;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Servers;

// Persistence-boundary models of server management; not API responses.

public sealed record VersionFeatureEntry(
    string Key,
    FeatureVerification Verification,
    string Reason);

// One owned, non-deleted server with its pinned version's adapter contract.
public sealed record ServerManagementContext(
    ServerCardEntry Card,
    PublisherType PublisherType,
    string ConfigurationJson,
    long ConfigurationRevision,
    string UserManifestJson,
    RegisteredAdapter? Adapter,
    string? AdapterConfigurationJson,
    DateTimeOffset? FeaturesVerifiedAt,
    IReadOnlyList<VersionFeatureEntry> VersionFeatures,
    // Adapters registered for the game; used to describe unknown features.
    IReadOnlyList<RegisteredAdapter> GameAdapters,
    DateTimeOffset? CurrentOperationCancellationRequestedAt,
    // The deployment target's infrastructure provider, if it has one.
    string? HostingProviderName = null);

// A running server due for metric samples; the player count is recorded only
// when its version verified player history.
public sealed record MetricSamplingCandidate(ServerMonitorRequest Request, bool RecordsPlayerCount);

public sealed record MetricSample(Guid ServerId, string Metric, DateTimeOffset ObservedAt, double Value);

public enum ContentAction
{
    Upload = 0,
    Activate = 1,
    Deactivate = 2,
    // Removes a staged item; the server does not load staged content.
    Delete = 3
}

// Validated parameters of an accepted operation. Executors use these values,
// never whatever happens to be current when they run.
public sealed record ServerOperationPayload
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public ShutdownMode? Mode { get; init; }
    public bool WarnPlayers { get; init; }
    // The owner's message broadcast with the countdown warnings.
    public string? WarningMessage { get; init; }

    // The validated message of the day (UpdateMotd).
    public string? Motd { get; init; }

    // A (mock) backup is recorded before the change.
    public bool Backup { get; init; }

    public long? ConfigurationRevision { get; init; }
    public JsonElement? Configuration { get; init; }

    public ContentAction? Action { get; init; }
    public Guid? UploadId { get; init; }
    public IReadOnlyList<ContentUploadFile>? Files { get; init; }
    // Mod file name or world name the action applies to.
    public string? Name { get; init; }
    // World activation: the name the replaced world is kept under; its own
    // folder name when null.
    public string? PreviousName { get; init; }

    public string Serialize() => JsonSerializer.Serialize(this, JsonOptions);

    public static ServerOperationPayload Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new ServerOperationPayload();
        }

        try
        {
            return JsonSerializer.Deserialize<ServerOperationPayload>(json, JsonOptions) ?? new ServerOperationPayload();
        }
        catch (JsonException)
        {
            return new ServerOperationPayload();
        }
    }
}

// A configuration change accepted together with its operation: the instance's
// configuration and revision are updated in the same transaction.
public sealed record ConfigurationChange(string ConfigurationJson, long ExpectedRevision);

// The result an operation stores when it finishes. Notes are safe, user-facing
// remarks such as undelivered warnings or a shutdown that had to be forced.
public static class ServerOperationResult
{
    public static IReadOnlyList<string> Notes(string? resultJson)
    {
        if (string.IsNullOrWhiteSpace(resultJson))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(resultJson);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty("notes", out var notes) &&
                   notes.ValueKind == JsonValueKind.Array
                ? notes.EnumerateArray()
                    .Where(note => note.ValueKind == JsonValueKind.String)
                    .Select(note => note.GetString()!)
                    .Take(10)
                    .ToArray()
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
