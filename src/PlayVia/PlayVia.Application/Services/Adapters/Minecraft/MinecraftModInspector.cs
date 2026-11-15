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

    // Fabric mod IDs; anything else in "depends" is not repeated to the owner.
    [GeneratedRegex("^[a-z][a-z0-9_-]{1,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ModIdPattern();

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
        var provided = new HashSet<string>(StringComparer.Ordinal);
        var required = new List<(string File, IReadOnlyList<string> Mods)>();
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

            if (!ServerContentNamePolicy.IsValidModFileName(file.Path, MinecraftAdapter.ModFileExtension))
            {
                issues.Add(new UploadIssue(
                    "mod_invalid_name",
                    "Mod files must be .jar files whose names use letters, digits, '.', '_', '+' or '-'.",
                    Path: file.Path));
                continue;
            }

            await using var stream = await extracted.OpenReadAsync(file.Path, cancellationToken);
            var (loaders, description, id, requires) = Inspect(stream);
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
                if (id is not null)
                {
                    provided.Add(id);
                }

                if (requires.Count > 0)
                {
                    required.Add((file.Path, requires));
                }
            }
        }

        // The loader refuses to start when a required mod is missing, so the
        // owner learns about it now rather than from a server that stops.
        var notes = required
            .Select(item => (item.File, Missing: item.Mods.Where(mod => !provided.Contains(mod)).ToArray()))
            .Where(item => item.Missing.Length > 0)
            .Select(item =>
                $"{item.File} requires {string.Join(", ", item.Missing)}. The server does not start unless " +
                (item.Missing.Length == 1 ? "that mod is" : "those mods are") + " active too.")
            .Append("A matching mod loader does not guarantee that a mod works with this Minecraft version or with other mods.")
            .ToArray();
        return new ContentValidationResult(issues.Count == 0 ? accepted : [], issues, notes);
    }

    private static Loader Required(MinecraftDistribution distribution) => distribution switch
    {
        MinecraftDistribution.Fabric => Loader.Fabric,
        MinecraftDistribution.Quilt => Loader.Quilt,
        MinecraftDistribution.Forge => Loader.Forge,
        _ => Loader.NeoForge
    };

    // Platform entries of fabric.mod.json "depends", not mods.
    private static readonly HashSet<string> Platform = new(StringComparer.Ordinal)
    {
        "minecraft", "java", "fabricloader", "fabric-loader", "quilt_loader"
    };

    private static (HashSet<Loader>? Loaders, string? Description, string? Id, IReadOnlyList<string> Requires) Inspect(Stream stream)
    {
        try
        {
            using var jar = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            var loaders = new HashSet<Loader>();
            string? description = null;
            string? id = null;
            IReadOnlyList<string> requires = [];

            if (Read(jar, "fabric.mod.json") is { } fabric)
            {
                loaders.Add(Loader.Fabric);
                (description, id, requires) = DescribeFabric(fabric);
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

            return (loaders, description, id, requires);
        }
        catch (InvalidDataException)
        {
            return (null, null, null, []);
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

    private static (string? Description, string? Id, IReadOnlyList<string> Requires) DescribeFabric(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var id = Text(root, "id");
            var version = Text(root, "version");
            var hasDepends = root.TryGetProperty("depends", out var depends) && depends.ValueKind == JsonValueKind.Object;
            var minecraft = hasDepends ? Text(depends, "minecraft") : null;
            var requires = hasDepends
                ? depends.EnumerateObject()
                    .Select(item => Shorten(item.Name))
                    .Where(name => !Platform.Contains(name) && ModIdPattern().IsMatch(name))
                    .Distinct(StringComparer.Ordinal)
                    .Take(20)
                    .ToArray()
                : [];
            return id is null
                ? (null, null, requires)
                : ($"{id} {version}".Trim() + (minecraft is null ? string.Empty : $" (declares Minecraft {minecraft})"), id, requires);
        }
        catch (JsonException)
        {
            return (null, null, []);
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
