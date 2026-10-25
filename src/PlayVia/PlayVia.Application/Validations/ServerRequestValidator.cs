using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Validations;

// Cheap, structural checks of server and draft requests. Configuration values
// are validated separately against the pinned version's manifest.
public static partial class ServerRequestValidator
{
    public const int MaxNameLength = 64;
    public const int MaxConfigurationFields = 200;
    public const int MaxConfigurationKeyLength = 128;
    public const int MaxConfigurationBytes = 64 * 1024;

    [GeneratedRegex("^[A-Za-z0-9._:-]{8,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdempotencyKeyPattern();

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<ServerIssue> ValidateCreate(CreateServerRequest request)
    {
        var issues = new List<ServerIssue>();
        if (request.ServerDefinitionVersionId == Guid.Empty)
        {
            issues.Add(new("version_required", "Select a server definition version.", "serverDefinitionVersionId"));
        }

        ValidateName(request.Name, required: true, issues);
        ValidateConfiguration(request.Configuration, issues);
        ValidateHostingMode(request.HostingMode, issues);
        ValidateIdempotencyKey(request.IdempotencyKey, issues);
        return issues;
    }

    public static IReadOnlyList<ServerIssue> ValidateDraft(SaveServerDraftRequest request)
    {
        var issues = new List<ServerIssue>();
        if (request.ServerDefinitionVersionId == Guid.Empty)
        {
            issues.Add(new("version_required", "Select a server definition version.", "serverDefinitionVersionId"));
        }

        // A draft may be work in progress, but its name is what identifies it.
        ValidateName(request.Name, required: true, issues);
        ValidateConfiguration(request.Configuration, issues);
        ValidateHostingMode(request.HostingMode, issues);
        return issues;
    }

    public static void ValidateIdempotencyKey(string? key, List<ServerIssue> issues)
    {
        if (key is not null && !IdempotencyKeyPattern().IsMatch(key))
        {
            issues.Add(new(
                "idempotency_key_invalid",
                "The idempotency key must be 8-128 letters, digits, '.', '_', ':' or '-'.",
                "idempotencyKey"));
        }
    }

    public static string NormalizeName(string name) => name.Trim();

    public static string SerializeConfiguration(IReadOnlyDictionary<string, JsonElement>? configuration) =>
        JsonSerializer.Serialize(
            configuration ?? new Dictionary<string, JsonElement>(),
            JsonOptions);

    public static IReadOnlyDictionary<string, JsonElement> DeserializeConfiguration(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, JsonOptions)
                ?? new Dictionary<string, JsonElement>();
        }
        catch (JsonException)
        {
            return new Dictionary<string, JsonElement>();
        }
    }

    private static void ValidateName(string? name, bool required, List<ServerIssue> issues)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            if (required)
            {
                issues.Add(new("name_required", "Enter a server name.", "name"));
            }

            return;
        }

        if (trimmed.Length > MaxNameLength || trimmed.Any(char.IsControl))
        {
            issues.Add(new(
                "name_invalid",
                $"The server name must be at most {MaxNameLength} characters and must not contain control characters.",
                "name"));
        }
    }

    private static void ValidateConfiguration(
        IReadOnlyDictionary<string, JsonElement>? configuration,
        List<ServerIssue> issues)
    {
        if (configuration is null)
        {
            return;
        }

        if (configuration.Count > MaxConfigurationFields ||
            configuration.Keys.Any(key => key.Length is 0 or > MaxConfigurationKeyLength))
        {
            issues.Add(new(
                "configuration_invalid",
                $"The configuration may contain at most {MaxConfigurationFields} fields with names of 1-{MaxConfigurationKeyLength} characters.",
                "configuration"));
            return;
        }

        if (Encoding.UTF8.GetByteCount(SerializeConfiguration(configuration)) > MaxConfigurationBytes)
        {
            issues.Add(new(
                "configuration_too_large",
                $"The configuration exceeds the {MaxConfigurationBytes} byte limit.",
                "configuration"));
        }
    }

    private static void ValidateHostingMode(HostingMode mode, List<ServerIssue> issues)
    {
        if (!Enum.IsDefined(mode))
        {
            issues.Add(new("hosting_mode_invalid", "Select a hosting mode.", "hostingMode"));
        }
    }
}
