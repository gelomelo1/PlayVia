using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Services.Adapters;

// Validates a version's adapter configuration against the database registry,
// the code implementation and the package's Compose service:
//   1. the adapter is registered, available and implemented;
//   2. every declared feature is registered for it, available and implemented;
//   3. the adapter verifies the declared runtime against the package;
//   4. every declared feature is compatible with that runtime.
// Nothing is inferred from the adapter key alone; only declared features that
// pass verification are saved as Verified.
public sealed partial class AdapterConfigurationValidator(
    IAdapterRegistryRepository registry,
    IGameAdapterRegistry adapters,
    IComposeServiceReader composeReader)
{
    public const int MaxConfigurationBytes = 16 * 1024;
    public const int MaxFeatures = 50;

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceNamePattern();

    [GeneratedRegex("^[a-z][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    public async Task<(VerifiedAdapterConfiguration? Result, IReadOnlyList<UploadIssue> Issues)> ValidateAsync(
        string? adapterConfigurationJson,
        string gameKey,
        string composeYaml,
        MonitoringConfiguration? monitoring,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(adapterConfigurationJson))
        {
            // No adapter: the version's features stay unknown, which is reported as such.
            return (null, []);
        }

        var issues = new List<UploadIssue>();
        var configuration = Parse(adapterConfigurationJson, issues);
        if (configuration is null)
        {
            return (null, issues);
        }

        var registered = await registry.FindAdapterAsync(configuration.Adapter, cancellationToken);
        var adapter = adapters.Find(configuration.Adapter);
        if (registered is null || adapter is null)
        {
            return (null, [Issue("adapter_not_registered", $"The adapter '{Shorten(configuration.Adapter)}' is not registered.", "adapter.adapter")]);
        }

        if (registered.Status != RegistryStatus.Available)
        {
            return (null, [Issue("adapter_unavailable", $"The adapter '{registered.Name}' is {Describe(registered.Status)}.", "adapter.adapter")]);
        }

        if (!registered.SupportedGames.Contains(gameKey, StringComparer.Ordinal))
        {
            return (null, [Issue("adapter_game_mismatch", $"The adapter '{registered.Name}' does not support this server definition's game.", "adapter.adapter")]);
        }

        foreach (var key in configuration.Features)
        {
            var feature = registered.Features.FirstOrDefault(item => item.Key == key);
            if (feature is null)
            {
                issues.Add(Issue("feature_not_registered", $"The feature '{Shorten(key)}' is not registered for the adapter '{registered.Name}'.", "adapter.features"));
            }
            else if (!adapter.ImplementedFeatures.Contains(key))
            {
                issues.Add(Issue("feature_not_implemented", $"{feature.Name} is registered, but the adapter '{registered.Name}' has no implementation of it. {feature.Requirements}", "adapter.features"));
            }
            else if (feature.Status != RegistryStatus.Available)
            {
                issues.Add(Issue("feature_unavailable", $"{feature.Name} is {Describe(feature.Status)} and cannot be declared. {feature.Requirements}", "adapter.features"));
            }
        }

        if (issues.Count > 0)
        {
            return (null, issues);
        }

        var compose = composeReader.Read(composeYaml);
        if (compose.Issues.Count > 0)
        {
            return (null, compose.Issues);
        }

        if (!compose.Services.TryGetValue(configuration.Service, out var service))
        {
            return (null, [Issue("adapter_service_missing", $"The Compose file has no service named '{configuration.Service}'.", "adapter.service")]);
        }

        var result = adapter.Validate(new AdapterValidationContext(configuration, service, monitoring));
        if (result.Issues.Count > 0 || result.NormalizedConfigurationJson is null)
        {
            return (null, result.Issues.Count > 0 ? result.Issues : [Issue("adapter_configuration_invalid", "The adapter configuration is invalid.", "adapter")]);
        }

        // A declared feature is a claim; an unsupported claim fails the upload.
        foreach (var evaluation in result.Features.Where(item => item.Verification != FeatureVerification.Verified))
        {
            var name = registered.Features.First(item => item.Key == evaluation.Key).Name;
            issues.Add(Issue("feature_incompatible", $"{name} cannot be supported: {evaluation.Reason}", "adapter.features"));
        }

        if (issues.Count > 0)
        {
            return (null, issues);
        }

        return (new VerifiedAdapterConfiguration(
            registered.Id,
            result.NormalizedConfigurationJson,
            result.Features
                .Select(item => new VerifiedFeature(
                    registered.Features.First(feature => feature.Key == item.Key).Id,
                    item.Key,
                    item.Verification,
                    item.Reason))
                .ToArray()), []);
    }

    private static AdapterConfiguration? Parse(string json, List<UploadIssue> issues)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaxConfigurationBytes)
        {
            issues.Add(Issue("adapter_configuration_invalid", $"The adapter configuration exceeds {MaxConfigurationBytes} bytes.", "adapter"));
            return null;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            issues.Add(Issue("adapter_configuration_invalid", "The adapter configuration is not valid JSON.", "adapter"));
            return null;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                issues.Add(Issue("adapter_configuration_invalid", "The adapter configuration must be a JSON object.", "adapter"));
                return null;
            }

            string? adapter = null;
            string? service = null;
            var runtime = default(JsonElement);
            var features = new List<string>();
            foreach (var property in root.EnumerateObject())
            {
                switch (property.Name)
                {
                    case "adapter" when property.Value.ValueKind == JsonValueKind.String:
                        adapter = property.Value.GetString();
                        break;
                    case "service" when property.Value.ValueKind == JsonValueKind.String:
                        service = property.Value.GetString();
                        break;
                    case "runtime":
                        runtime = property.Value.Clone();
                        break;
                    case "features" when property.Value.ValueKind == JsonValueKind.Array:
                        foreach (var item in property.Value.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.String || !KeyPattern().IsMatch(item.GetString()!))
                            {
                                issues.Add(Issue("adapter_configuration_invalid", "Feature keys must be lowercase identifiers.", "adapter.features"));
                            }
                            else if (features.Contains(item.GetString()!))
                            {
                                issues.Add(Issue("adapter_configuration_invalid", $"The feature '{item.GetString()}' is declared twice.", "adapter.features"));
                            }
                            else
                            {
                                features.Add(item.GetString()!);
                            }
                        }

                        break;
                    default:
                        issues.Add(Issue("adapter_configuration_invalid", $"The adapter configuration property '{Shorten(property.Name)}' is not supported or has the wrong type.", $"adapter.{Shorten(property.Name)}"));
                        break;
                }
            }

            if (adapter is null || !KeyPattern().IsMatch(adapter))
            {
                issues.Add(Issue("adapter_configuration_invalid", "The adapter key is required.", "adapter.adapter"));
            }

            if (service is null || !ServiceNamePattern().IsMatch(service))
            {
                issues.Add(Issue("adapter_configuration_invalid", "The adapter service must name a Compose service.", "adapter.service"));
            }

            if (features.Count > MaxFeatures)
            {
                issues.Add(Issue("adapter_configuration_invalid", $"At most {MaxFeatures} features may be declared.", "adapter.features"));
            }

            return issues.Count == 0 ? new AdapterConfiguration(adapter!, service!, runtime, features) : null;
        }
    }

    private static string Describe(RegistryStatus status) => status switch
    {
        RegistryStatus.ComingSoon => "coming soon",
        RegistryStatus.Disabled => "disabled",
        _ => "available"
    };

    private static UploadIssue Issue(string code, string message, string property) =>
        new(code, message, Property: property);

    private static string Shorten(string value) =>
        value.Length <= 64 ? value : value[..64] + "...";
}
