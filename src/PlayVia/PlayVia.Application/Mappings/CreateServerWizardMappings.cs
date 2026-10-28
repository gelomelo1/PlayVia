using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Services;
using PlayVia.Domain.Validations;

namespace PlayVia.Application.Mappings;

public static class CreateServerWizardMappings
{
    public static CreateServerGameDto ToGame(
        CreateServerGameEntry game,
        ExternalGameMetadata? metadata) =>
        new(
            game.Id,
            metadata?.Name ?? string.Empty,
            metadata?.Description ?? string.Empty,
            (metadata?.Tags ?? [])
                .Where(tag => !string.IsNullOrWhiteSpace(tag))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(5)
                .ToArray(),
            metadata?.CoverImage ?? string.Empty,
            metadata?.BannerImage ?? string.Empty,
            metadata?.Genre ?? string.Empty);

    public static CreateServerWithGameDto ToWithGame(
        CreateServerGameEntry entry,
        ExternalGameMetadata? metadata) =>
        new(
            ToGame(entry, metadata),
            entry.ServerDefinitions.Select(ToDefinition).ToArray());

    public static CreateServerWithDefinitionDto ToWithDefinition(
        CreateServerGameEntry entry,
        CreateServerDefinitionEntry definition,
        ExternalGameMetadata? metadata) =>
        new(ToGame(entry, metadata), ToDefinition(definition));

    public static CreateServerWithVersionDto ToWithVersion(
        CreateServerGameEntry entry,
        CreateServerDefinitionEntry definition,
        CreateServerVersionEntry version,
        ExternalGameMetadata? metadata) =>
        new(ToGame(entry, metadata), ToDefinition(definition), ToVersion(version));

    private static CreateServerDefinitionDto ToDefinition(
        CreateServerDefinitionEntry definition) =>
        new(
            definition.Id,
            definition.GameId,
            definition.Name,
            definition.Description,
            definition.Publisher,
            definition.PublisherType,
            definition.Status,
            definition.Versions.Select(ToVersion).ToArray());

    private static CreateServerVersionDto ToVersion(CreateServerVersionEntry version)
    {
        var (fields, warning) = ParseManifest(version.UserManifestJson);
        return new CreateServerVersionDto(
            version.Id,
            version.Version,
            version.Description,
            version.Status,
            version.PublishedAt,
            version.ManifestSchemaVersion,
            GameVersionTagPolicy.NormalizeTags(version.Tags),
            fields,
            warning);
    }

    // Configuration fields of a manifest, or a warning when none can be offered.
    public static (IReadOnlyList<CreateServerConfigFieldDto> Fields, string? Warning)
        ParseManifest(string? manifest)
    {
        if (string.IsNullOrWhiteSpace(manifest))
        {
            return ([], "Configuration is unavailable because this version has no user manifest.");
        }

        var result = UserManifestParser.ParseManifest(
            manifest,
            new PackageLimits().MaxManifestFields);
        return result.Manifest is { } parsed && result.IsValid
            ? (parsed.Fields.Select(ToField).ToArray(), null)
            : ([], "Configuration is unavailable because this version's user manifest is invalid.");
    }

    private static CreateServerConfigFieldDto ToField(ManifestField field) =>
        new(
            field.Id,
            field.Label,
            field.Type,
            field.Default,
            field.Section,
            field.Placeholder,
            field.Options?
                .Select(option => new CreateServerSelectOptionDto(option.Label, option.Value))
                .ToArray(),
            field.Min,
            field.Max,
            field.Step,
            field.Hint,
            field.Regex,
            field.RegexErrorMessage,
            field.MinErrorMessage,
            field.MaxErrorMessage,
            field.Required,
            field.RequiredErrorMessage);
}
