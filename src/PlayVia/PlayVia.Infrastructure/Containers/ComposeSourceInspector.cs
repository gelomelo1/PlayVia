using PlayVia.Application.Dtos.VersionUploads;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace PlayVia.Infrastructure.Containers;

// `docker compose config` resolves include/extends before the effective
// configuration exists, so references to files outside the package must be
// rejected from the raw YAML first. Every mapping in the document is checked,
// including anchored definitions that are merged into services.
public static class ComposeSourceInspector
{
    private static readonly string[] ForbiddenKeys = ["extends", "env_file"];

    public static IReadOnlyList<UploadIssue> Inspect(string yaml)
    {
        var issues = new List<UploadIssue>();
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(yaml));
        }
        catch (YamlException)
        {
            issues.Add(Issue("The Compose file is not valid YAML.", "$"));
            return issues;
        }

        if (stream.Documents.Count != 1 ||
            stream.Documents[0].RootNode is not YamlMappingNode root)
        {
            issues.Add(Issue("The Compose file must contain exactly one YAML mapping.", "$"));
            return issues;
        }

        if (root.Children.ContainsKey(new YamlScalarNode("include")))
        {
            issues.Add(Issue("'include' is not supported; a package must be self-contained.", "include"));
        }

        var reported = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mapping in stream.Documents[0].AllNodes.OfType<YamlMappingNode>())
        {
            foreach (var key in ForbiddenKeys)
            {
                if (mapping.Children.ContainsKey(new YamlScalarNode(key)) && reported.Add(key))
                {
                    issues.Add(Issue(
                        $"'{key}' is not supported in PlayVia packages; a package must be self-contained.",
                        key));
                }
            }
        }

        return issues;
    }

    private static UploadIssue Issue(string message, string property) =>
        new("compose_policy_violation", message, PackageConventions.ComposeFileName, property);
}
