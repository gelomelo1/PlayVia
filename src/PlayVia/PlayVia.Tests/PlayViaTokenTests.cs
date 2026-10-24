using System.Text;
using System.Text.Json;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Services;

namespace PlayVia.Tests;

public sealed class PlayViaTokenTests
{
    private static readonly PlayViaTokenScanner Scanner = new();
    private static readonly PlayViaTokenRenderer Renderer = new();

    private static TokenScanResult Scan(string text) =>
        Scanner.Scan(Encoding.UTF8.GetBytes(text));

    private static string Render(string text, params (string Id, string Value)[] values)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var rendered = Renderer.Render(
            bytes,
            Scanner.Scan(bytes),
            values.ToDictionary(item => item.Id, item => item.Value));
        return Encoding.UTF8.GetString(rendered.Content);
    }

    [Fact]
    public void ScanFindsDeclaredTokensWithLineAndColumn()
    {
        var scan = Scan("a: {{playvia.server-name}}\nb:  \"{{playvia.max-players}}\" x {{playvia.server-name}}");

        Assert.Empty(scan.Malformed);
        Assert.Collection(
            scan.Occurrences,
            first =>
            {
                Assert.Equal("playvia.server-name", first.Identifier);
                Assert.Equal((1, 4), (first.Line, first.Column));
                Assert.False(first.IsEscaped);
            },
            second =>
            {
                Assert.Equal("playvia.max-players", second.Identifier);
                Assert.Equal((2, 6), (second.Line, second.Column));
            },
            third => Assert.Equal((2, 33), (third.Line, third.Column)));
    }

    [Theory]
    [InlineData("{{playvia.}}")]
    [InlineData("{{playvia.1abc}}")]
    [InlineData("{{playvia.-x}}")]
    [InlineData("{{ playvia.name }}")]
    [InlineData("{{playvia.name }}")]
    [InlineData("{{PlayVia.name}}")]
    [InlineData("{{PLAYVIA.name}}")]
    [InlineData("{{playvia.name")]
    [InlineData("{{playvia.na me}}")]
    [InlineData("{{playvia.na.me}}")]
    [InlineData("{{playvia.a{{playvia.b}}")]
    public void ScanReportsMalformedTokens(string text)
    {
        Assert.NotEmpty(Scan(text).Malformed);
    }

    [Theory]
    [InlineData("MAX_PLAYERS: ${MAX_PLAYERS}")]
    [InlineData("MAX_PLAYERS: $MAX_PLAYERS and ${MAX_PLAYERS:-20}")]
    [InlineData("{{ .Values.replicas }} {{foo}} {{ variable }} {playvia.name}")]
    [InlineData("playvia.name and {{other.playvia.name}}")]
    public void ScanIgnoresEnvironmentAndUnrelatedPlaceholders(string text)
    {
        var scan = Scan(text);

        Assert.Empty(scan.Occurrences);
        Assert.Empty(scan.Malformed);
    }

    [Fact]
    public void ScanIsCaseSensitiveForIdentifiers()
    {
        var scan = Scan("{{playvia.Server-Name}} {{playvia.server-name}}");

        Assert.Equal(["playvia.Server-Name", "playvia.server-name"], scan.Occurrences.Select(item => item.Identifier));
    }

    [Fact]
    public void ScanTreatsFilesWithTokensAndInvalidUtf8AsUnsupportedText()
    {
        var bytes = new byte[] { 0xFF, 0xFE, 0x00 }
            .Concat(Encoding.ASCII.GetBytes("{{playvia.name}}"))
            .ToArray();

        var scan = Scanner.Scan(bytes);

        Assert.False(scan.IsText);
        Assert.True(scan.HasAnyToken);
    }

    [Fact]
    public void EscapedTokenIsLiteralAndOnlyOneBackslashIsConsumed()
    {
        Assert.Equal(
            @"keep {{playvia.name}} and \{{playvia.name}} and C:\dir\file",
            Render(
                @"keep \{{playvia.name}} and \\{{playvia.name}} and C:\dir\file",
                ("playvia.name", "value")));
    }

    [Fact]
    public void EscapedTokenIsNotAFieldTokenOccurrence()
    {
        var scan = Scan(@"\{{playvia.undeclared}}");

        var occurrence = Assert.Single(scan.Occurrences);
        Assert.True(occurrence.IsEscaped);
        Assert.False(scan.HasUnescapedTokens);
        Assert.Empty(scan.Malformed);
    }

    [Fact]
    public void RenderReplacesEveryOccurrenceLiterallyAndPreservesOtherText()
    {
        var rendered = Render(
            "a={{playvia.x}};b={{playvia.y}};a={{playvia.x}}; ${KEEP} $KEEP",
            ("playvia.x", "1"),
            ("playvia.y", "two"));

        Assert.Equal("a=1;b=two;a=1; ${KEEP} $KEEP", rendered);
    }

    [Fact]
    public void RenderDoesNotExpandValuesThatLookLikeTokensOrBraces()
    {
        var rendered = Render(
            "x={{playvia.x}} y={{playvia.y}}",
            ("playvia.x", "{{playvia.y}}"),
            ("playvia.y", "{{ }} }} {{playvia.x}} ${HOME}"));

        Assert.Equal("x={{playvia.y}} y={{ }} }} {{playvia.x}} ${HOME}", rendered);
    }

    [Fact]
    public void RenderRecordsReplacementCountsAndProtectedRanges()
    {
        var bytes = Encoding.UTF8.GetBytes(@"{{playvia.x}} {{playvia.x}} \{{playvia.z}}");
        var rendered = Renderer.Render(
            bytes,
            Scanner.Scan(bytes),
            new Dictionary<string, string> { ["playvia.x"] = "v" });

        Assert.Equal(2, rendered.ReplacementCounts["playvia.x"]);
        Assert.Equal(3, rendered.ProtectedRanges.Count);
    }

    [Fact]
    public void RenderPreservesUtf8Content()
    {
        Assert.Equal("név: ő — Ünïcode", Render("név: {{playvia.x}} — Ünïcode", ("playvia.x", "ő")));
    }

    [Fact]
    public void ScanColumnsCountCharactersNotBytes()
    {
        var scan = Scan("ő{{playvia.x}}");

        Assert.Equal(2, Assert.Single(scan.Occurrences).Column);
    }

    [Fact]
    public void ManifestValueResolverMapsFieldIdsToLiteralValues()
    {
        var manifest = UserManifestParser.ParseManifest(UploadPipelineHost.ManifestJson, 200).Manifest!;
        var resolver = new ManifestValueResolver(new PackageLimits());

        var result = resolver.Resolve(
            manifest,
            new Dictionary<string, JsonElement> { ["max-players"] = JsonSerializer.SerializeToElement(5) });

        Assert.True(result.IsValid);
        Assert.Equal("Default Name", result.TokenValues["playvia.server-name"]);
        Assert.Equal("5", result.TokenValues["playvia.max-players"]);
    }

    [Theory]
    [InlineData("unknown", "\"x\"")]
    [InlineData("max-players", "\"five\"")]
    [InlineData("max-players", "500")]
    [InlineData("max-players", "2.5")]
    [InlineData("server-name", "5")]
    [InlineData("server-name", "\"line\\nbreak\"")]
    public void ManifestValueResolverRejectsInvalidValues(string field, string json)
    {
        var manifest = UserManifestParser.ParseManifest(UploadPipelineHost.ManifestJson, 200).Manifest!;
        var resolver = new ManifestValueResolver(new PackageLimits());

        var result = resolver.Resolve(
            manifest,
            new Dictionary<string, JsonElement> { [field] = JsonDocument.Parse(json).RootElement.Clone() });

        Assert.False(result.IsValid);
        Assert.DoesNotContain(result.Issues, issue => issue.Message.Contains("line"));
    }

    [Fact]
    public void ManifestValueResolverAppliesRegexAndCustomRangeMessages()
    {
        const string manifestJson =
            """
            {
              "fields": [
                { "id": "name", "label": "Name", "type": "text", "default": "Safe name", "section": "Basic", "regex": "^[A-Za-z ]+$", "regexErrorMessage": "Use letters and spaces only." },
                { "id": "players", "label": "Players", "type": "number", "default": 10, "section": "Gameplay", "min": 1, "max": 20, "minErrorMessage": "At least one player is required.", "maxErrorMessage": "No more than 20 players are supported." },
                { "id": "modes", "label": "Modes", "type": "multi-select", "default": ["survival"], "section": "Gameplay", "options": [{ "label": "Survival", "value": "survival" }, { "label": "Creative", "value": "creative" }] },
                { "id": "difficulty", "label": "Difficulty", "type": "autocomplete", "default": "normal", "section": "Gameplay", "options": [{ "label": "Normal", "value": "normal" }] },
                { "id": "tags", "label": "Tags", "type": "multi-autocomplete", "default": ["community"], "section": "Gameplay", "options": [{ "label": "Community", "value": "community" }] }
              ]
            }
            """;
        var manifest = UserManifestParser.ParseManifest(manifestJson, 200).Manifest!;
        var resolver = new ManifestValueResolver(new PackageLimits());

        var regexFailure = resolver.Resolve(manifest, new Dictionary<string, JsonElement>
        {
            ["name"] = JsonSerializer.SerializeToElement("Name123")
        });
        Assert.Contains(regexFailure.Issues, issue => issue.Message.Contains("Use letters and spaces only."));

        var minFailure = resolver.Resolve(manifest, new Dictionary<string, JsonElement>
        {
            ["players"] = JsonSerializer.SerializeToElement(0)
        });
        Assert.Contains(minFailure.Issues, issue => issue.Message.Contains("At least one player is required."));

        var maxFailure = resolver.Resolve(manifest, new Dictionary<string, JsonElement>
        {
            ["players"] = JsonSerializer.SerializeToElement(21)
        });
        Assert.Contains(maxFailure.Issues, issue => issue.Message.Contains("No more than 20 players are supported."));
    }

    [Fact]
    public void ManifestValueResolverAllowsEmptyOptionalValuesAndRejectsEmptyRequiredValues()
    {
        const string manifestJson =
            """
            { "fields": [
              { "id": "name", "label": "Name", "type": "text", "default": "Name", "section": "Basic", "requiredErrorMessage": "Name is required." },
              { "id": "notes", "label": "Notes", "type": "text", "default": "", "section": "Basic", "required": false, "regex": "^.+$" },
              { "id": "players", "label": "Players", "type": "number", "default": 10, "section": "Basic", "required": false, "min": 1, "max": 20 },
              { "id": "mode", "label": "Mode", "type": "select", "default": "normal", "section": "Basic", "required": false, "options": [{ "label": "Normal", "value": "normal" }] },
              { "id": "tags", "label": "Tags", "type": "multi-select", "default": ["community"], "section": "Basic", "required": false, "options": [{ "label": "Community", "value": "community" }] }
            ] }
            """;
        var manifest = UserManifestParser.ParseManifest(manifestJson, 200).Manifest!;
        var resolver = new ManifestValueResolver(new PackageLimits());

        var optionalEmptyValues = resolver.Resolve(manifest, new Dictionary<string, JsonElement>
        {
            ["notes"] = JsonSerializer.SerializeToElement("  "),
            ["players"] = JsonSerializer.SerializeToElement(""),
            ["mode"] = JsonSerializer.SerializeToElement(""),
            ["tags"] = JsonSerializer.SerializeToElement(Array.Empty<string>())
        });
        Assert.True(optionalEmptyValues.IsValid);

        var requiredEmptyValue = resolver.Resolve(manifest, new Dictionary<string, JsonElement>
        {
            ["name"] = JsonSerializer.SerializeToElement("  ")
        });
        Assert.False(requiredEmptyValue.IsValid);
        Assert.Contains(requiredEmptyValue.Issues, issue => issue.Message.Contains("Name is required."));
    }

    [Fact]
    public void ManifestValueResolverUsesRegexTimeoutForUserValues()
    {
        const string manifestJson =
            """
            { "fields": [ { "id": "name", "label": "Name", "type": "text", "default": "a", "section": "Basic", "regex": "^(a+)+$" } ] }
            """;
        var manifest = UserManifestParser.ParseManifest(manifestJson, 200).Manifest!;
        var resolver = new ManifestValueResolver(new PackageLimits());
        var hostileNearMatch = JsonSerializer.SerializeToElement(new string('a', 4095) + "!");

        var result = resolver.Resolve(
            manifest,
            new Dictionary<string, JsonElement> { ["name"] = hostileNearMatch });

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Message.Contains("could not be validated safely"));
    }

    [Fact]
    public void ManifestValueResolverValidatesMultiAndAutocompleteValues()
    {
        const string manifestJson =
            """
            {
              "fields": [
                { "id": "modes", "label": "Modes", "type": "multi-select", "default": ["survival"], "section": "Gameplay", "options": [{ "label": "Survival", "value": "survival" }, { "label": "Creative", "value": "creative" }] },
                { "id": "difficulty", "label": "Difficulty", "type": "autocomplete", "default": "normal", "section": "Gameplay", "options": [{ "label": "Normal", "value": "normal" }] },
                { "id": "tags", "label": "Tags", "type": "multi-autocomplete", "default": ["community"], "section": "Gameplay", "options": [{ "label": "Community", "value": "community" }] }
              ]
            }
            """;
        var manifest = UserManifestParser.ParseManifest(manifestJson, 200).Manifest!;
        var resolver = new ManifestValueResolver(new PackageLimits());
        var valid = resolver.Resolve(manifest, new Dictionary<string, JsonElement>
        {
            ["modes"] = JsonSerializer.SerializeToElement(new[] { "survival", "creative" }),
            ["difficulty"] = JsonSerializer.SerializeToElement("normal"),
            ["tags"] = JsonSerializer.SerializeToElement(new[] { "community" })
        });
        var invalid = resolver.Resolve(manifest, new Dictionary<string, JsonElement>
        {
            ["modes"] = JsonSerializer.SerializeToElement(new[] { "unknown" })
        });

        Assert.True(valid.IsValid);
        Assert.False(invalid.IsValid);
    }

    [Fact]
    public async Task RenderedCopyDetectsUnresolvedTokensButNotInsertedOrEscapedLiterals()
    {
        var scanner = new PlayViaTokenScanner();
        var resolver = new PackageTokenResolver();
        var manifest = UserManifestParser.ParseManifest(UploadPipelineHost.ManifestJson, 200).Manifest!;
        var content = Encoding.UTF8.GetBytes(
            "{{playvia.server-name}} {{playvia.max-players}} \\{{playvia.literal}}");
        var files = new[] { new PackageFile("docker-compose.yml", content.Length) };
        var scans = new[] { new PackageFileScan("docker-compose.yml", scanner.Scan(content)) };
        var resolved = resolver.Resolve(manifest, files, scans).Manifest!;
        var values = new Dictionary<string, string>
        {
            ["playvia.server-name"] = "{{playvia.max-players}}",
            ["playvia.max-players"] = "{{playvia.literal}}"
        };

        await using var host = UploadPipelineHost.Create();
        var workspaces = host.Services.GetService(typeof(PlayVia.Application.Interfaces.IWorkspaceProvider))
            as PlayVia.Application.Interfaces.IWorkspaceProvider;
        await using var source = await workspaces!.CreateAsync(Guid.NewGuid(), "extracted", default);
        await using var target = await workspaces.CreateAsync(Guid.NewGuid(), "rendered", default);
        await using (var stream = await source.CreateAsync("docker-compose.yml", default))
        {
            await stream.WriteAsync(content);
        }

        var good = await new PackageRenderer(scanner, new PlayViaTokenRenderer())
            .RenderAsync(source, target, files, scans, resolved, values, default);
        Assert.True(good.IsValid);

        // A renderer that forgets to replace a token must be caught by verification.
        var broken = await new PackageRenderer(scanner, new SkippingRenderer())
            .RenderAsync(source, target, files, scans, resolved, values, default);
        Assert.Contains(broken.Issues, issue => issue.Code == "token_unresolved");
    }

    private sealed class SkippingRenderer : PlayVia.Application.Interfaces.IPlayViaTokenRenderer
    {
        public RenderedFile Render(
            ReadOnlySpan<byte> content,
            TokenScanResult scan,
            IReadOnlyDictionary<string, string> tokenValues) =>
            new(content.ToArray(), [], new Dictionary<string, int>());
    }
}
