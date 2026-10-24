using System.Text.Json;
using System.Text.RegularExpressions;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Validations;

namespace PlayVia.Application.Services;

// The single parser of UserManifestJson. The Create Server wizard and the
// upload pipeline both rely on it so that one rule set defines a valid manifest.
//
// Schema (version 1):
//   { "schemaVersion": 1 (optional),
//     "fields":   [ { id, label, type, default, section, ... } ] }
public sealed class UserManifestParser(PackageLimits limits) : IUserManifestParser
{
    public const int SupportedSchemaVersion = 1;

    private static readonly HashSet<string> SupportedFieldTypes =
        ["text", "number", "checkbox", "select", "radio", "slider", "textarea",
         "multi-select", "autocomplete", "multi-autocomplete"];

    internal static readonly TimeSpan RegexMatchTimeout = TimeSpan.FromMilliseconds(100);

    private static readonly HashSet<string> ManifestProperties = ["schemaVersion", "fields"];

    public ManifestParseResult Parse(string userManifestJson) =>
        ParseManifest(userManifestJson, limits.MaxManifestFields);

    public static ManifestParseResult ParseManifest(string? json, int maxFields)
    {
        var issues = new List<UploadIssue>();
        if (string.IsNullOrWhiteSpace(json))
        {
            return Fail(issues, "manifest_required", "The user manifest is empty.", "userManifestJson");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        }
        catch (JsonException)
        {
            return Fail(issues, "manifest_invalid_json", "The user manifest is not valid JSON.", "userManifestJson");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Fail(issues, "manifest_not_object", "The user manifest must be a JSON object.", "$");
            }

            var unknown = root.EnumerateObject().FirstOrDefault(item => !ManifestProperties.Contains(item.Name));
            if (unknown.Value.ValueKind != JsonValueKind.Undefined)
            {
                var message = unknown.Name == "bindings"
                    ? "The 'bindings' property is no longer supported. PlayVia tokens are implicitly bound to fields by ID."
                    : $"The manifest property '{Shorten(unknown.Name)}' is not supported.";
                return Fail(issues, "manifest_property_unknown", message, Shorten(unknown.Name));
            }

            var schemaVersion = SupportedSchemaVersion;
            if (root.TryGetProperty("schemaVersion", out var schemaElement) &&
                (schemaElement.ValueKind != JsonValueKind.Number ||
                 !schemaElement.TryGetInt32(out schemaVersion) ||
                 schemaVersion != SupportedSchemaVersion))
            {
                return Fail(
                    issues,
                    "manifest_schema_unsupported",
                    $"Only manifest schema version {SupportedSchemaVersion} is supported.",
                    "schemaVersion");
            }

            if (!root.TryGetProperty("fields", out var fieldsElement) ||
                fieldsElement.ValueKind != JsonValueKind.Array)
            {
                return Fail(issues, "manifest_fields_missing", "The manifest requires a 'fields' array.", "fields");
            }

            if (fieldsElement.GetArrayLength() > maxFields)
            {
                return Fail(issues, "manifest_too_many_fields", $"The manifest declares more than {maxFields} fields.", "fields");
            }

            var fields = ParseFields(fieldsElement, issues);
            return issues.Count == 0
                ? new ManifestParseResult(new UserManifest(schemaVersion, fields), [])
                : new ManifestParseResult(null, issues);
        }
    }

    private static List<ManifestField> ParseFields(JsonElement fieldsElement, List<UploadIssue> issues)
    {
        var fields = new List<ManifestField>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var element in fieldsElement.EnumerateArray())
        {
            var property = $"fields[{index++}]";
            var error = TryParseField(element, out var field);
            if (error is not null)
            {
                issues.Add(new UploadIssue("manifest_field_invalid", error.Value.Message, Property: $"{property}.{error.Value.Property}"));
                continue;
            }

            if (!ids.Add(field!.Id))
            {
                issues.Add(new UploadIssue(
                    "manifest_duplicate_id",
                    $"The field ID '{Shorten(field.Id)}' is declared more than once.",
                    Property: $"{property}.id"));
                continue;
            }

            fields.Add(field);
        }

        return fields;
    }

    private static (string Property, string Message)? TryParseField(
        JsonElement element,
        out ManifestField? field)
    {
        field = null;
        if (element.ValueKind != JsonValueKind.Object)
        {
            return ("$", "A field must be an object.");
        }

        if (!TryGetNonEmptyString(element, "id", out var id))
        {
            return ("id", "A field requires a non-empty string 'id'.");
        }

        if (!PlayViaTokenSyntax.IsValidIdentifier(PlayViaTokenSyntax.Prefix + id))
        {
            return ("id", "A field ID used for PlayVia tokens must start with an ASCII letter and contain only ASCII letters, digits, '_' or '-'; the complete token identifier must not exceed 100 characters.");
        }

        if (!TryGetNonEmptyString(element, "label", out var label))
        {
            return ("label", "A field requires a non-empty string 'label'.");
        }

        if (!TryGetNonEmptyString(element, "type", out var type) || !SupportedFieldTypes.Contains(type))
        {
            return ("type", "The field type is missing or unsupported.");
        }

        if (!TryGetNonEmptyString(element, "section", out var section))
        {
            return ("section", "A field requires a non-empty string 'section'.");
        }

        if (!element.TryGetProperty("default", out var defaultValue) || !IsValidDefault(type, defaultValue))
        {
            return ("default", "The field requires a default value that matches its type.");
        }

        if (!TryGetOptionalString(element, "placeholder", out var placeholder))
        {
            return ("placeholder", "'placeholder' must be a string.");
        }

        if (!TryGetOptionalString(element, "hint", out var hint))
        {
            return ("hint", "'hint' must be a string.");
        }

        if (!TryGetOptionalString(element, "regex", out var regex))
        {
            return ("regex", "'regex' must be a string.");
        }

        if (!TryGetOptionalString(element, "regexErrorMessage", out var regexErrorMessage))
        {
            return ("regexErrorMessage", "'regexErrorMessage' must be a string.");
        }

        if (!TryGetOptionalString(element, "minErrorMessage", out var minErrorMessage))
        {
            return ("minErrorMessage", "'minErrorMessage' must be a string.");
        }

        if (!TryGetOptionalString(element, "maxErrorMessage", out var maxErrorMessage))
        {
            return ("maxErrorMessage", "'maxErrorMessage' must be a string.");
        }

        if (!TryGetOptionalBoolean(element, "required", out var required))
        {
            return ("required", "'required' must be a boolean.");
        }

        if (!TryGetOptionalString(element, "requiredErrorMessage", out var requiredErrorMessage))
        {
            return ("requiredErrorMessage", "'requiredErrorMessage' must be a string.");
        }

        if (requiredErrorMessage is not null && !required)
        {
            return ("requiredErrorMessage", "'requiredErrorMessage' can only be used when the field is required.");
        }

        if (regex is not null && type is not ("text" or "textarea") ||
            regexErrorMessage is not null && regex is null ||
            regex is not null && !IsValidRegex(regex))
        {
            return ("regex", "The regex must be a valid pattern for a text or textarea field.");
        }

        List<ManifestOption>? options = null;
        if (element.TryGetProperty("options", out var optionsElement))
        {
            if (!IsOptionFieldType(type) || optionsElement.ValueKind != JsonValueKind.Array)
            {
                return ("options", "Only select, radio, autocomplete and multi-choice fields declare an 'options' array.");
            }

            options = [];
            foreach (var optionElement in optionsElement.EnumerateArray())
            {
                if (optionElement.ValueKind != JsonValueKind.Object ||
                    !TryGetNonEmptyString(optionElement, "label", out var optionLabel) ||
                    !optionElement.TryGetProperty("value", out var optionValue) ||
                    !IsOptionValue(optionValue) ||
                    options.Any(option => ValuesEqual(option.Value, optionValue)))
                {
                    return ("options", "Each option needs a label and a unique string or number value.");
                }

                options.Add(new ManifestOption(optionLabel, optionValue.Clone()));
            }

            if (options.Count == 0 || !DefaultMatchesOptions(type, defaultValue, options, required))
            {
                return ("options", "Options must not be empty and must contain every default value.");
            }
        }
        else if (IsOptionFieldType(type))
        {
            return ("options", "Select, radio, autocomplete and multi-choice fields require 'options'.");
        }

        if (!TryGetOptionalNumber(element, "min", out var min) ||
            !TryGetOptionalNumber(element, "max", out var max) ||
            !TryGetOptionalNumber(element, "step", out var step) ||
            (min.HasValue || max.HasValue || step.HasValue) && type is not ("number" or "slider") ||
            min.HasValue && max.HasValue && min.Value > max.Value ||
            step.HasValue && step.Value <= 0 ||
            minErrorMessage is not null && !min.HasValue ||
            maxErrorMessage is not null && !max.HasValue ||
            defaultValue.ValueKind == JsonValueKind.Number &&
            (min.HasValue && defaultValue.GetDouble() < min.Value ||
             max.HasValue && defaultValue.GetDouble() > max.Value))
        {
            return ("min", "The min, max and step constraints are invalid for this field.");
        }

        if (regex is not null &&
            !(defaultValue.ValueKind == JsonValueKind.String &&
              string.IsNullOrWhiteSpace(defaultValue.GetString()) && !required) &&
            !MatchesRegex(defaultValue.GetString()!, regex))
        {
            return ("regex", "The default value does not match the declared regex.");
        }

        field = new ManifestField(
            id, label, type, defaultValue.Clone(), section, placeholder,
            options, min, max, step, hint, regex, regexErrorMessage, minErrorMessage, maxErrorMessage,
            required, requiredErrorMessage);
        return null;
    }

    private static bool IsValidDefault(string type, JsonElement value) =>
        type switch
        {
            "text" or "textarea" => value.ValueKind == JsonValueKind.String,
            "number" or "slider" =>
                value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) &&
                double.IsFinite(number),
            "checkbox" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "select" or "radio" or "autocomplete" => IsOptionValue(value),
            "multi-select" or "multi-autocomplete" =>
                value.ValueKind == JsonValueKind.Array && value.EnumerateArray().All(IsOptionValue),
            _ => false
        };


    private static bool IsOptionFieldType(string type) =>
        type is "select" or "radio" or "multi-select" or "autocomplete" or "multi-autocomplete";

    private static bool DefaultMatchesOptions(
        string type,
        JsonElement defaultValue,
        IReadOnlyList<ManifestOption> options,
        bool required)
    {
        if (!required && IsEmptyDefault(type, defaultValue))
        {
            return true;
        }

        var values = type is "multi-select" or "multi-autocomplete"
            ? defaultValue.EnumerateArray().ToArray()
            : [defaultValue];

        return values.All(value => options.Any(option => ValuesEqual(option.Value, value))) &&
               !values.Select((value, index) => values.Take(index).Any(previous =>
                   ValuesEqual(previous, value))).Any(duplicate => duplicate);
    }

    private static bool IsEmptyDefault(string type, JsonElement value) =>
        (type is "select" or "radio" or "autocomplete") &&
        value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString());

    private static bool IsValidRegex(string pattern)
    {
        try
        {
            _ = new Regex(pattern, RegexOptions.CultureInvariant, RegexMatchTimeout);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool MatchesRegex(string value, string pattern)
    {
        try
        {
            return Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant, RegexMatchTimeout);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }


    private static bool IsOptionValue(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ||
        value.ValueKind == JsonValueKind.Number &&
        value.TryGetDouble(out var number) &&
        double.IsFinite(number);

    internal static bool ValuesEqual(JsonElement left, JsonElement right)
    {
        if (left.ValueKind != right.ValueKind)
        {
            return false;
        }

        return left.ValueKind switch
        {
            JsonValueKind.String => left.GetString() == right.GetString(),
            JsonValueKind.Number => left.GetDouble() == right.GetDouble(),
            JsonValueKind.True or JsonValueKind.False => left.GetBoolean() == right.GetBoolean(),
            _ => false
        };
    }

    private static bool TryGetNonEmptyString(JsonElement element, string propertyName, out string value)
    {
        value = string.Empty;
        return element.TryGetProperty(propertyName, out var property) &&
               property.ValueKind == JsonValueKind.String &&
               !string.IsNullOrWhiteSpace(value = property.GetString()!);
    }

    private static bool TryGetOptionalString(JsonElement element, string propertyName, out string? value)
    {
        value = null;
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString();
        return true;
    }

    private static bool TryGetOptionalBoolean(JsonElement element, string propertyName, out bool value)
    {
        value = true;
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return true;
        }

        if (property.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        value = property.GetBoolean();
        return true;
    }

    private static bool TryGetOptionalNumber(JsonElement element, string propertyName, out double? value)
    {
        value = null;
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.Number ||
            !property.TryGetDouble(out var number) ||
            !double.IsFinite(number))
        {
            return false;
        }

        value = number;
        return true;
    }

    private static ManifestParseResult Fail(
        List<UploadIssue> issues,
        string code,
        string message,
        string property)
    {
        issues.Add(new UploadIssue(code, message, Property: property));
        return new ManifestParseResult(null, issues);
    }

    private static string Shorten(string value) =>
        value.Length <= 80 ? value : value[..80] + "...";
}
