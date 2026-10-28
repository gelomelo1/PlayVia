using System.Text.Json;

namespace PlayVia.Application.Services.Adapters;

// Reads the adapter key of a normalized adapter configuration
// ({ "adapter": "<key>", ... }), which every adapter's normalization writes.
public static class AdapterConfigurationKey
{
    public static string? Of(string? normalizedConfigurationJson)
    {
        if (string.IsNullOrWhiteSpace(normalizedConfigurationJson))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(normalizedConfigurationJson);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty("adapter", out var adapter) &&
                   adapter.ValueKind == JsonValueKind.String
                ? adapter.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
