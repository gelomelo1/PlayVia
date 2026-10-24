using System.Text.Json;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Services;

namespace PlayVia.Tests;

public sealed class ManifestAndTokenTests
{
    private static readonly PlayViaTokenScanner Scanner = new();

    private static ManifestParseResult Parse(string json) =>
        new UserManifestParser(new PackageLimits()).Parse(json);

    private static string FieldsManifest =>
        """
        {
          "fields": [
            { "id": "server-name", "label": "Name", "type": "text", "default": "x", "section": "Basic" },
            { "id": "max-players", "label": "Max", "type": "number", "default": 20, "section": "Gameplay" }
          ]
        }
        """;

    private static TokenResolution Resolve(
        string manifestJson,
        params (string Path, string Content)[] files)
    {
        var manifest = Parse(manifestJson).Manifest!;
        var contents = files.Select(file => (file.Path, Bytes: System.Text.Encoding.UTF8.GetBytes(file.Content))).ToArray();
        return new PackageTokenResolver().Resolve(
            manifest,
            contents.Select(file => new PackageFile(file.Path, file.Bytes.Length)).ToArray(),
            contents.Select(file => new PackageFileScan(file.Path, Scanner.Scan(file.Bytes))).ToArray());
    }

    [Fact]
    public void ParsesFieldsWithoutTokenDeclarations()
    {
        var result = Parse(FieldsManifest);

        Assert.True(result.IsValid);
        Assert.Equal(["server-name", "max-players"], result.Manifest!.Fields.Select(field => field.Id));
        Assert.All(result.Manifest.Fields, field => Assert.True(field.Required));
    }

    [Fact]
    public void RejectsBindingsPropertyAsUnsupported()
    {
        var result = Parse("""{ "fields": [], "bindings": [] }""");

        var issue = Assert.Single(result.Issues);
        Assert.Equal("manifest_property_unknown", issue.Code);
        Assert.Equal("bindings", issue.Property);
        Assert.Contains("implicitly bound to fields by ID", issue.Message);
    }

    [Theory]
    [InlineData("1invalid")]
    [InlineData("a.b")]
    [InlineData("a b")]
    [InlineData("_invalid")]
    [InlineData("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijklmnopq")]
    public void RejectsFieldIdsThatCannotBeTokenNames(string id)
    {
        var json = $$"""{ "fields": [ { "id": "{{id}}", "label": "Name", "type": "text", "default": "x", "section": "Basic" } ] }""";

        var issue = Assert.Single(Parse(json).Issues);
        Assert.Equal("fields[0].id", issue.Property);
        Assert.Contains("field ID used for PlayVia tokens", issue.Message);
    }

    [Fact]
    public void ParsesNewChoiceTypesAndTextValidationRules()
    {
        var result = Parse(
            """
            {
              "fields": [
                { "id": "name", "label": "Name", "type": "text", "default": "Safe name", "section": "Basic", "regex": "^[A-Za-z ]+$", "regexErrorMessage": "Letters only." },
                { "id": "notes", "label": "Notes", "type": "textarea", "default": "hello", "section": "Basic", "regex": "^hello$" },
                { "id": "modes", "label": "Modes", "type": "multi-select", "default": ["survival"], "section": "Gameplay", "options": [{ "label": "Survival", "value": "survival" }, { "label": "Creative", "value": "creative" }] },
                { "id": "difficulty", "label": "Difficulty", "type": "autocomplete", "default": "normal", "section": "Gameplay", "options": [{ "label": "Normal", "value": "normal" }] },
                { "id": "tags", "label": "Tags", "type": "multi-autocomplete", "default": ["community"], "section": "Gameplay", "options": [{ "label": "Community", "value": "community" }] }
              ]
            }
            """);

        Assert.True(result.IsValid);
        Assert.Equal(
            ["text", "textarea", "multi-select", "autocomplete", "multi-autocomplete"],
            result.Manifest!.Fields.Select(field => field.Type));
        Assert.Equal("^[A-Za-z ]+$", result.Manifest.Fields[0].Regex);
        Assert.Equal("Letters only.", result.Manifest.Fields[0].RegexErrorMessage);
    }

    [Fact]
    public void ParsesOptionalFieldsAndRequiredErrorMessages()
    {
        var result = Parse(
            """
            { "fields": [
              { "id": "notes", "label": "Notes", "type": "textarea", "default": "", "section": "Basic", "required": false, "regex": "^.+$" },
              { "id": "mode", "label": "Mode", "type": "select", "default": "", "section": "Basic", "required": false, "options": [{ "label": "Easy", "value": "easy" }] },
              { "id": "name", "label": "Name", "type": "text", "default": "Name", "section": "Basic", "requiredErrorMessage": "Enter a name." }
            ] }
            """);

        Assert.True(result.IsValid);
        Assert.False(result.Manifest!.Fields[0].Required);
        Assert.False(result.Manifest.Fields[1].Required);
        Assert.Equal("Enter a name.", result.Manifest.Fields[2].RequiredErrorMessage);
        Assert.True(result.Manifest.Fields[2].Required);
    }

    [Theory]
    [InlineData("required", "\"false\"")]
    [InlineData("required", "null")]
    [InlineData("requiredErrorMessage", "false")]
    public void RejectsMalformedRequiredProperties(string property, string value)
    {
        var issue = Assert.Single(Parse(
            $$"""{ "fields": [ { "id": "x", "label": "X", "type": "text", "default": "ok", "section": "Basic", "{{property}}": {{value}} } ] }""").Issues);

        Assert.Equal($"fields[0].{property}", issue.Property);
    }

    [Fact]
    public void RejectsTextDefaultsThatDoNotMatchTheirRegex()
    {
        var result = Parse(
            """{ "fields": [ { "id": "name", "label": "Name", "type": "text", "default": "invalid", "section": "Basic", "regex": "^valid$" } ] }""");

        Assert.Contains(result.Issues, issue => issue.Property == "fields[0].regex");
    }

    [Theory]
    [InlineData("text", "regex", "[")]
    [InlineData("number", "regex", "^1$")]
    [InlineData("text", "regexErrorMessage", "Letters only.")]
    public void RejectsInvalidRegexDeclarations(string type, string property, string value)
    {
        var fieldValue = type == "number" ? "1" : "\"x\"";
        var json = $$"""
            { "fields": [ { "id": "x", "label": "X", "type": "{{type}}", "default": {{fieldValue}}, "section": "S", "{{property}}": {{JsonSerializer.Serialize(value)}} } ] }
            """;

        Assert.Contains(Parse(json).Issues, issue => issue.Property == "fields[0].regex" || issue.Property == "fields[0].regexErrorMessage");
    }

    [Theory]
    [InlineData("not json", "manifest_invalid_json")]
    [InlineData("[]", "manifest_not_object")]
    [InlineData("""{ "schemaVersion": 2, "fields": [] }""", "manifest_schema_unsupported")]
    [InlineData("""{ "fields": [], "bindings": [] }""", "manifest_property_unknown")]
    [InlineData("""{ "fields": [ { "id": "a", "label": "A", "type": "nope", "default": 1, "section": "S" } ] }""", "manifest_field_invalid")]
    [InlineData("""{ "fields": [ { "id": "a", "label": "A", "type": "text", "default": "x", "section": "S" }, { "id": "a", "label": "B", "type": "text", "default": "y", "section": "S" } ] }""", "manifest_duplicate_id")]
    public void RejectsInvalidManifests(string json, string code)
    {
        Assert.Contains(Parse(json).Issues, issue => issue.Code == code);
    }

    [Fact]
    public void IssuesNameTheOffendingProperty()
    {
        var result = Parse("""{ "fields": [], "bindings": [] }""");

        Assert.Equal("bindings", Assert.Single(result.Issues).Property);
    }

    [Fact]
    public void ResolverBuildsManifestWithPathsAndMultipleOccurrences()
    {
        var resolution = Resolve(
            UploadPipelineHost.ManifestJson,
            ("docker-compose.yml", "name: {{playvia.server-name}}\nmax: {{playvia.max-players}}\nagain: {{playvia.server-name}}"),
            ("config/server.properties", "motd={{playvia.server-name}}"),
            ("config/README.txt", "nothing here ${MAX_PLAYERS}"));

        Assert.True(resolution.IsValid);
        var resolved = resolution.Manifest!;
        Assert.Equal("docker-compose.yml", resolved.ComposeFile);
        Assert.Equal(["config/server.properties", "docker-compose.yml"], resolved.TemplateFiles);

        var name = resolved.Fields.Single(field => field.Id == "server-name");
        Assert.Equal("text", name.FieldType);
        Assert.Equal(["config/server.properties", "docker-compose.yml"], name.Files.Select(file => file.Path));
        var compose = name.Files.Single(file => file.Path == "docker-compose.yml");
        Assert.Equal([(1, 7), (3, 8)], compose.Occurrences.Select(item => (item.Line, item.Column)));
    }

    [Fact]
    public void ResolvedManifestRoundTripsThroughJson()
    {
        var resolved = Resolve(
            UploadPipelineHost.ManifestJson,
            ("docker-compose.yml", "{{playvia.server-name}} {{playvia.max-players}}")).Manifest!;

        var json = JsonSerializer.Serialize(resolved, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var parsed = JsonSerializer.Deserialize<ResolvedManifest>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.Contains("\"templateFiles\"", json);
        Assert.DoesNotContain("/workspaces", json);
        Assert.Equal(resolved.Fields.Count, parsed!.Fields.Count);
        Assert.Equal("docker-compose.yml", parsed.Fields[0].Files[0].Path);
    }

    [Fact]
    public void RejectsUndeclaredTokenWithAdviceToDeclareOrEscape()
    {
        var resolution = Resolve(
            UploadPipelineHost.ManifestJson,
            ("docker-compose.yml", "{{playvia.server-name}} {{playvia.max-players}} {{playvia.surprise}}"));

        var issue = Assert.Single(resolution.Issues);
        Assert.Equal("token_undeclared", issue.Code);
        Assert.Equal("playvia.surprise", issue.TokenId);
        Assert.Equal("docker-compose.yml", issue.Path);
        Assert.Contains("Declare a field with ID 'surprise'", issue.Message);
        Assert.Contains("escape", issue.Message);
    }

    [Fact]
    public void MatchingIsExactAndCaseSensitive()
    {
        var resolution = Resolve(
            UploadPipelineHost.ManifestJson,
            ("docker-compose.yml", "{{playvia.Server-Name}} {{playvia.max-players}}"));

        var issue = Assert.Single(resolution.Issues);
        Assert.Equal("token_undeclared", issue.Code);
        Assert.Equal("playvia.Server-Name", issue.TokenId);
    }

    [Fact]
    public void FieldWithoutTokenIsAllowed()
    {
        var resolution = Resolve(FieldsManifest, ("docker-compose.yml", "static configuration"));

        Assert.True(resolution.IsValid);
        Assert.Empty(resolution.Manifest!.Fields.Single(field => field.Id == "server-name").Files);
        Assert.Empty(resolution.Manifest.Fields.Single(field => field.Id == "max-players").Files);
    }

    [Fact]
    public void EscapedTokensNeitherSatisfyNorViolateDeclarations()
    {
        var resolution = Resolve(
            UploadPipelineHost.ManifestJson,
            ("docker-compose.yml", @"{{playvia.server-name}} {{playvia.max-players}} \{{playvia.undeclared}} \{{playvia.max-players}}"));

        Assert.True(resolution.IsValid);
        var occurrences = resolution.Manifest!.Fields.Single(field => field.Id == "max-players").Files.Single().Occurrences;
        Assert.Single(occurrences);
    }

    [Fact]
    public void RejectsMalformedTokensWithLocation()
    {
        var resolution = Resolve(
            UploadPipelineHost.ManifestJson,
            ("docker-compose.yml", "{{playvia.server-name}} {{playvia.max-players}}\nbad: {{ playvia.x }}"));

        var issue = Assert.Single(resolution.Issues);
        Assert.Equal("token_malformed", issue.Code);
        Assert.Equal((2, 6), (issue.Line, issue.Column));
    }

    [Fact]
    public void RejectsTokensInsideBinaryFiles()
    {
        var manifest = Parse(UploadPipelineHost.ManifestJson).Manifest!;
        var binary = new byte[] { 0, 1, 2, 0xFF }.Concat("{{playvia.server-name}}"u8.ToArray()).ToArray();
        var compose = System.Text.Encoding.UTF8.GetBytes("{{playvia.server-name}} {{playvia.max-players}}");

        var resolution = new PackageTokenResolver().Resolve(
            manifest,
            [new PackageFile("docker-compose.yml", compose.Length), new PackageFile("assets/data.bin", binary.Length)],
            [
                new PackageFileScan("docker-compose.yml", Scanner.Scan(compose)),
                new PackageFileScan("assets/data.bin", Scanner.Scan(binary))
            ]);

        Assert.Contains(
            resolution.Issues,
            issue => issue is { Code: "token_in_unsupported_file", Path: "assets/data.bin" });
    }

    [Fact]
    public void RequiresRootLevelComposeFile()
    {
        var resolution = Resolve(
            UploadPipelineHost.ManifestJson,
            ("nested/docker-compose.yml", "{{playvia.server-name}} {{playvia.max-players}}"));

        Assert.Contains(resolution.Issues, issue => issue.Code == "compose_file_missing");
    }
}
