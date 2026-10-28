using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Domain.Validations;

namespace PlayVia.Application.Services.Adapters.Minecraft;

// Validates uploaded mod JARs against the server's mod loader using the
// metadata each loader requires. A matching loader does not make a mod safe or
// compatible with every game version; that is reported to the user, not claimed.
public static partial class MinecraftModInspector
{
    private const int MaxMetadataBytes = 64 * 1024;

    [GeneratedRegex(@"modId\s*=\s*""([^""]{1,64})""[\s\S]*?version\s*=\s*""([^""]{1,64})""", RegexOptions.CultureInvariant)]
    private static partial Regex ModsTomlPattern();

    private enum Loader
    {
        Fabric,
        Quilt,
        Forge,
        NeoForge
    }

    public static async Task<ContentValidationResult> ValidateAsync(
        MinecraftDistribution distribution,
        IWorkspaceDirectory extracted,
        IReadOnlyList<PackageFile> files,
        CancellationToken cancellationToken)
    {
        var issues = new List<UploadIssue>();
        var accepted = new List<ContentUploadFile>();
        if (!MinecraftModManagementFeature.ModLoaders.Contains(distribution))
        {
            issues.Add(new UploadIssue("mods_unsupported", $"{distribution} servers do not load mods."));
            return new ContentValidationResult([], issues, []);
        }

        foreach (var file in files)
        {
            if (file.Path.Contains('/', StringComparison.Ordinal))
            {
                issues.Add(new UploadIssue(
                    "mod_unexpected_path",
                    "Place mod files at the root of the archive; folders are not supported.",
                    Path: file.Path));
                continue;
            }

            if (!ServerContentNamePolicy.IsValidModFileName(file.Path))
            {
                issues.Add(new UploadIssue(
                    "mod_invalid_name",
                    "Mod files must be .jar files whose names use letters, digits, '.', '_', '+' or '-'.",
                    Path: file.Path));
                continue;
            }

            await using var stream = await extracted.OpenReadAsync(file.Path, cancellationToken);
            var (loaders, description) = Inspect(stream);
            if (loaders is null)
            {
                issues.Add(new UploadIssue("mod_invalid", "The file is not a valid JAR archive.", Path: file.Path));
            }
            else if (loaders.Count == 0)
            {
                issues.Add(new UploadIssue("mod_unrecognized", "The JAR contains no Fabric, Quilt, Forge or NeoForge mod metadata.", Path: file.Path));
            }
            else if (!loaders.Contains(Required(distribution)) &&
                     !(distribution == MinecraftDistribution.Quilt && loaders.Contains(Loader.Fabric)))
            {
                issues.Add(new UploadIssue(
                    "mod_incompatible",
                    $"This mod is for {string.Join(" or ", loaders)}, but the server uses {distribution}.",
                    Path: file.Path));
            }
            else
            {
                accepted.Add(new ContentUploadFile(file.Path, file.Path, file.SizeBytes, description));
            }
        }

        return new ContentValidationResult(
            issues.Count == 0 ? accepted : [],
            issues,
            ["A matching mod loader does not guarantee that a mod works with this Minecraft version or with other mods."]);
    }

    private static Loader Required(MinecraftDistribution distribution) => distribution switch
    {
        MinecraftDistribution.Fabric => Loader.Fabric,
        MinecraftDistribution.Quilt => Loader.Quilt,
        MinecraftDistribution.Forge => Loader.Forge,
        _ => Loader.NeoForge
    };

    private static (HashSet<Loader>? Loaders, string? Description) Inspect(Stream stream)
    {
        try
        {
            using var jar = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            var loaders = new HashSet<Loader>();
            string? description = null;

            if (Read(jar, "fabric.mod.json") is { } fabric)
            {
                loaders.Add(Loader.Fabric);
                description = DescribeFabric(fabric);
            }

            if (Read(jar, "quilt.mod.json") is not null)
            {
                loaders.Add(Loader.Quilt);
            }

            if (Read(jar, "META-INF/neoforge.mods.toml") is { } neoforge)
            {
                loaders.Add(Loader.NeoForge);
                description ??= DescribeToml(neoforge);
            }

            if (Read(jar, "META-INF/mods.toml") is { } forge)
            {
                // Before NeoForge 20.5 both loaders used mods.toml.
                loaders.Add(Loader.Forge);
                loaders.Add(Loader.NeoForge);
                description ??= DescribeToml(forge);
            }

            return (loaders, description);
        }
        catch (InvalidDataException)
        {
            return (null, null);
        }
    }

    private static string? Read(ZipArchive jar, string name)
    {
        var entry = jar.GetEntry(name);
        if (entry is null || entry.Length > MaxMetadataBytes)
        {
            return null;
        }

        using var reader = new StreamReader(entry.Open());
        var buffer = new char[MaxMetadataBytes];
        var read = reader.ReadBlock(buffer, 0, buffer.Length);
        return new string(buffer, 0, read);
    }

    private static string? DescribeFabric(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var id = Text(root, "id");
            var version = Text(root, "version");
            var minecraft = root.TryGetProperty("depends", out var depends) && depends.ValueKind == JsonValueKind.Object
                ? Text(depends, "minecraft")
                : null;
            return id is null
                ? null
                : $"{id} {version}".Trim() + (minecraft is null ? string.Empty : $" (declares Minecraft {minecraft})");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? DescribeToml(string toml)
    {
        var match = ModsTomlPattern().Match(toml);
        return match.Success ? $"{match.Groups[1].Value} {match.Groups[2].Value}".Trim() : null;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? Shorten(value.GetString()!)
            : null;

    private static string Shorten(string value) => value.Length <= 64 ? value : value[..64];
}
