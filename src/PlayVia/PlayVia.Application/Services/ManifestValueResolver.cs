using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

// Applies the manifest's field rules to smoke-test values or a real server
// configuration and turns them into literal token values.
public sealed class ManifestValueResolver(PackageLimits limits) : IManifestValueResolver
{
    public SmokeTestValues Resolve(
        UserManifest manifest,
        IReadOnlyDictionary<string, JsonElement> suppliedValues) =>
        Resolve(manifest, suppliedValues, ConfigurationValueContext.SmokeTest);

    public SmokeTestValues Resolve(
        UserManifest manifest,
        IReadOnlyDictionary<string, JsonElement> suppliedValues,
        ConfigurationValueContext context)
    {
        var issues = new List<UploadIssue>();
        var fields = manifest.Fields.ToDictionary(field => field.Id, StringComparer.Ordinal);

        foreach (var key in suppliedValues.Keys.Order(StringComparer.Ordinal))
        {
            if (!fields.ContainsKey(key))
            {
                issues.Add(new UploadIssue(
                    "config_unknown_field",
                    $"The {context.Subject} contains the unknown field '{Shorten(key)}'.",
                    Property: $"{context.PropertyPrefix}.{Shorten(key)}"));
            }
        }

        var literalByField = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in manifest.Fields)
        {
            var value = suppliedValues.TryGetValue(field.Id, out var supplied)
                ? supplied
                : field.Default;

            var error = Validate(field, value);
            if (error is not null)
            {
                issues.Add(new UploadIssue(
                    "config_value_invalid",
                    $"The {context.ValueSubject} for field '{field.Id}' is invalid: {error}",
                    Property: $"{context.PropertyPrefix}.{field.Id}"));
                continue;
            }

            literalByField[field.Id] = ToLiteral(value);
        }

        var tokenValues = new Dictionary<string, string>(StringComparer.Ordinal);
        if (issues.Count == 0)
        {
            foreach (var (fieldId, literal) in literalByField)
            {
                tokenValues[$"playvia.{fieldId}"] = literal;
            }
        }

        return new SmokeTestValues(tokenValues, issues);
    }

    private string? Validate(ManifestField field, JsonElement value)
    {
        if (IsEmpty(field, value))
        {
            return field.Required
                ? string.IsNullOrWhiteSpace(field.RequiredErrorMessage)
                    ? "a value is required."
                    : field.RequiredErrorMessage
                : null;
        }

        switch (field.Type)
        {
            case "text" or "textarea":
                if (value.ValueKind != JsonValueKind.String)
                {
                    return "a text value is required.";
                }

                var text = value.GetString()!;
                if (text.Length > limits.MaxTokenValueLength)
                {
                    return $"the value exceeds {limits.MaxTokenValueLength} characters.";
                }

                var allowedBreaks = field.Type == "textarea";
                if (text.Any(character => char.IsControl(character) &&
                                          !(allowedBreaks && character is '\n' or '\r' or '\t')))
                {
                    return "control characters are not allowed.";
                }

                if (field.Regex is not null)
                {
                    try
                    {
                        if (!Regex.IsMatch(
                                text,
                                field.Regex,
                                RegexOptions.CultureInvariant,
                                UserManifestParser.RegexMatchTimeout))
                        {
                            return string.IsNullOrWhiteSpace(field.RegexErrorMessage)
                                ? "the value does not match the required format."
                                : field.RegexErrorMessage;
                        }
                    }
                    catch (RegexMatchTimeoutException)
                    {
                        return "the value could not be validated safely.";
                    }
                }

                return null;

            case "number" or "slider":
                if (value.ValueKind != JsonValueKind.Number ||
                    !value.TryGetDouble(out var number) ||
                    !double.IsFinite(number))
                {
                    return "a finite number is required.";
                }

                if (field.Min is { } min && number < min)
                {
                    return string.IsNullOrWhiteSpace(field.MinErrorMessage)
                        ? "the number is below the minimum value."
                        : field.MinErrorMessage;
                }

                if (field.Max is { } max && number > max)
                {
                    return string.IsNullOrWhiteSpace(field.MaxErrorMessage)
                        ? "the number is above the maximum value."
                        : field.MaxErrorMessage;
                }

                if (field.Step is { } step)
                {
                    var origin = field.Min ?? 0;
                    var steps = (number - origin) / step;
                    if (Math.Abs(steps - Math.Round(steps)) > 1e-9)
                    {
                        return "the number does not match the step size.";
                    }
                }

                return null;

            case "checkbox":
                return value.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? null
                    : "true or false is required.";

            case "select" or "radio" or "autocomplete":
                return field.Options!.Any(option => UserManifestParser.ValuesEqual(option.Value, value))
                    ? null
                    : "the value is not one of the declared options.";

            case "multi-select" or "multi-autocomplete":
                if (value.ValueKind != JsonValueKind.Array)
                {
                    return "a list of selected options is required.";
                }

                var selected = value.EnumerateArray().ToArray();
                var containsUnknown = selected.Any(item => !field.Options!.Any(option =>
                    UserManifestParser.ValuesEqual(option.Value, item)));
                var containsDuplicate = selected
                    .Select((item, index) => selected.Take(index).Any(previous =>
                        UserManifestParser.ValuesEqual(previous, item)))
                    .Any(duplicate => duplicate);
                return !containsUnknown && !containsDuplicate
                    ? null
                    : "the selection contains an unknown or duplicate option.";

            default:
                return "the field type is not supported.";
        }
    }

    private static bool IsEmpty(ManifestField field, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        return field.Type switch
        {
            "text" or "textarea" or "number" or "slider" =>
                value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString()),
            "select" or "radio" or "autocomplete" =>
                value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString()) &&
                !field.Options!.Any(option => UserManifestParser.ValuesEqual(option.Value, value)),
            "multi-select" or "multi-autocomplete" =>
                value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0,
            _ => false
        };
    }

    private static string ToLiteral(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()!,
            JsonValueKind.Null => string.Empty,
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => value.TryGetInt64(out var integer)
                ? integer.ToString(CultureInfo.InvariantCulture)
                : value.GetDouble().ToString("R", CultureInfo.InvariantCulture),
            JsonValueKind.Array => JsonSerializer.Serialize(value),
            _ => throw new InvalidOperationException("Unsupported configuration value kind.")
        };

    private static string Shorten(string value) =>
        value.Length <= 80 ? value : value[..80] + "...";
}
