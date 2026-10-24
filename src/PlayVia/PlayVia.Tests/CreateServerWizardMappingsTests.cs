using System.Text.Json;
using PlayVia.Application.Dtos.Games;
using PlayVia.Application.Mappings;
using PlayVia.Domain.Enums;

namespace PlayVia.Tests;

public sealed class CreateServerWizardMappingsTests
{
    [Fact]
    public void MapsUserManifestFieldTypesDefaultsOptionsAndConstraints()
    {
        const string manifest =
            """
            {
              "fields": [
                { "id": "name", "label": "Name", "type": "text", "default": "World", "section": "Basic", "placeholder": "Enter a name" },
                { "id": "count", "label": "Count", "type": "number", "default": 8, "section": "Gameplay", "min": 1, "max": 16, "step": 1 },
                { "id": "enabled", "label": "Enabled", "type": "checkbox", "default": true, "section": "Gameplay" },
                { "id": "mode", "label": "Mode", "type": "select", "default": "normal", "section": "Gameplay", "options": [{ "label": "Normal", "value": "normal" }, { "label": "Hard", "value": "hard" }] },
                { "id": "map", "label": "Map", "type": "radio", "default": 2, "section": "Gameplay", "options": [{ "label": "First", "value": 1 }, { "label": "Second", "value": 2 }] },
                { "id": "distance", "label": "Distance", "type": "slider", "default": 6, "section": "Performance", "min": 2, "max": 12, "step": 2, "hint": "Chunks" },
                { "id": "notes", "label": "Notes", "type": "textarea", "default": "Welcome", "section": "Basic" }
              ]
            }
            """;
        var version = CreateVersion(manifest);
        var definition = CreateDefinitionEntry(version);

        var result = CreateServerWizardMappings.ToWithVersion(
            CreateGameEntry(definition),
            definition,
            version,
            new ExternalGameMetadata(
                "Example game",
                "Description",
                ["Tag"],
                "cover",
                "banner",
                "Genre"));

        Assert.Equal("Example game", result.Game.Name);
        var fields = result.Version.ConfigurationFields;
        Assert.Equal(
            ["text", "number", "checkbox", "select", "radio", "slider", "textarea"],
            fields.Select(field => field.Type));
        Assert.Equal("World", fields[0].Value.GetString());
        Assert.Equal("Enter a name", fields[0].Placeholder);
        Assert.Equal(1, fields[1].Min);
        Assert.Equal(16, fields[1].Max);
        Assert.Equal(1, fields[1].Step);
        Assert.Equal("Gameplay", fields[1].Section);
        Assert.Equal(
            "normal",
            Assert.IsType<JsonElement>(fields[3].Options![0].Value).GetString());
        Assert.Equal(
            2,
            Assert.IsType<JsonElement>(fields[4].Options![1].Value).GetInt32());
        Assert.Equal("Chunks", fields[5].Hint);
        Assert.Null(result.Version.ConfigurationWarning);
    }

    [Fact]
    public void MapsRegexMessagesAndNewFieldTypesToCreateWizardContracts()
    {
        const string manifest =
            """
            {
              "fields": [
                { "id": "name", "label": "Name", "type": "text", "default": "Server", "section": "Basic", "regex": "^[A-Za-z]+$", "regexErrorMessage": "Letters only.", "requiredErrorMessage": "Enter a name." },
                { "id": "players", "label": "Players", "type": "number", "default": 5, "section": "Gameplay", "min": 1, "max": 10, "minErrorMessage": "Too few.", "maxErrorMessage": "Too many." },
                { "id": "modes", "label": "Modes", "type": "multi-select", "default": ["survival"], "section": "Gameplay", "options": [{ "label": "Survival", "value": "survival" }] },
                { "id": "difficulty", "label": "Difficulty", "type": "autocomplete", "default": "normal", "section": "Gameplay", "required": false, "options": [{ "label": "Normal", "value": "normal" }] },
                { "id": "tags", "label": "Tags", "type": "multi-autocomplete", "default": ["community"], "section": "Gameplay", "options": [{ "label": "Community", "value": "community" }] }
              ]
            }
            """;
        var version = CreateVersion(manifest);
        var definition = CreateDefinitionEntry(version);
        var result = CreateServerWizardMappings.ToWithVersion(
            CreateGameEntry(definition), definition, version, null);

        var name = Assert.Single(result.Version.ConfigurationFields, field => field.Id == "name");
        Assert.Equal("^[A-Za-z]+$", name.Regex);
        Assert.Equal("Letters only.", name.RegexErrorMessage);
        Assert.True(name.Required);
        Assert.Equal("Enter a name.", name.RequiredErrorMessage);
        var difficulty = Assert.Single(result.Version.ConfigurationFields, field => field.Id == "difficulty");
        Assert.False(difficulty.Required);
        var players = Assert.Single(result.Version.ConfigurationFields, field => field.Id == "players");
        Assert.Equal("Too few.", players.MinErrorMessage);
        Assert.Equal("Too many.", players.MaxErrorMessage);
        Assert.Equal(
            ["multi-select", "autocomplete", "multi-autocomplete"],
            result.Version.ConfigurationFields.Skip(2).Select(field => field.Type));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("""{"fields":[{"id":"broken"}]}""")]
    public void InvalidOrMissingManifestProducesNoFieldsAndAnExplicitWarning(
        string manifest)
    {
        var version = CreateVersion(manifest);
        var definition = CreateDefinitionEntry(version);

        var result = CreateServerWizardMappings.ToWithVersion(
            CreateGameEntry(definition),
            definition,
            version,
            null);

        Assert.Empty(result.Version.ConfigurationFields);
        Assert.NotNull(result.Version.ConfigurationWarning);
    }

    private static CreateServerGameEntry CreateGameEntry(
        CreateServerDefinitionEntry definition) =>
        new(
            definition.GameId,
            "igdb",
            "123",
            [definition]);

    private static CreateServerDefinitionEntry CreateDefinitionEntry(
        CreateServerVersionEntry version) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Example definition",
            "Description",
            "PlayVia",
            PublisherType.Platform,
            ServerDefinitionStatus.Published,
            [version]);

    private static CreateServerVersionEntry CreateVersion(string manifest) =>
        new(
            Guid.NewGuid(),
            "1.0.0",
            "Release notes",
            ServerDefinitionVersionStatus.Published,
            DateTimeOffset.UtcNow,
            1,
            [],
            manifest);
}
