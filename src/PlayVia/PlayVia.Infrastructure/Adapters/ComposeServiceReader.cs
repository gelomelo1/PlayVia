using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace PlayVia.Infrastructure.Adapters;

// Reads service images and environment values from a package's Compose
// source, as written (PlayVia tokens are not rendered). Merge keys are
// rejected for services and environments, because values hidden behind them
// could otherwise make an adapter verify facts it did not actually see.
public sealed class ComposeServiceReader : IComposeServiceReader
{
    private const int MaxEnvironmentEntries = 500;

    public ComposeReadResult Read(string composeYaml)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(composeYaml));
        }
        catch (YamlException)
        {
            return Fail("The Compose file is not valid YAML.");
        }

        if (stream.Documents.Count != 1 ||
            stream.Documents[0].RootNode is not YamlMappingNode root ||
            !root.Children.TryGetValue(new YamlScalarNode("services"), out var servicesNode) ||
            servicesNode is not YamlMappingNode services)
        {
            return Fail("The Compose file must contain a services mapping.");
        }

        var result = new Dictionary<string, ComposeServiceInfo>(StringComparer.Ordinal);
        foreach (var (nameNode, serviceNode) in services.Children)
        {
            if (nameNode is not YamlScalarNode { Value: { } name } || serviceNode is not YamlMappingNode service)
            {
                continue;
            }

            if (HasMergeKey(service))
            {
                return Fail($"The service '{name}' uses a YAML merge key; adapter services must state their settings directly.");
            }

            string? image = service.Children.TryGetValue(new YamlScalarNode("image"), out var imageNode) &&
                            imageNode is YamlScalarNode { Value: { } imageValue }
                ? imageValue.Trim()
                : null;

            var environment = new Dictionary<string, string>(StringComparer.Ordinal);
            if (service.Children.TryGetValue(new YamlScalarNode("environment"), out var environmentNode))
            {
                switch (environmentNode)
                {
                    case YamlMappingNode mapping when HasMergeKey(mapping):
                        return Fail($"The environment of service '{name}' uses a YAML merge key.");
                    case YamlMappingNode mapping:
                        foreach (var (key, value) in mapping.Children.Take(MaxEnvironmentEntries))
                        {
                            if (key is YamlScalarNode { Value: { } variable })
                            {
                                environment[variable] = value is YamlScalarNode scalar ? scalar.Value ?? string.Empty : string.Empty;
                            }
                        }

                        break;
                    case YamlSequenceNode sequence:
                        foreach (var item in sequence.Children.Take(MaxEnvironmentEntries))
                        {
                            if (item is YamlScalarNode { Value: { } entry })
                            {
                                var separator = entry.IndexOf('=', StringComparison.Ordinal);
                                environment[separator < 0 ? entry : entry[..separator]] =
                                    separator < 0 ? string.Empty : entry[(separator + 1)..];
                            }
                        }

                        break;
                }
            }

            result[name] = new ComposeServiceInfo(name, image, environment);
        }

        return new ComposeReadResult(result, []);
    }

    private static bool HasMergeKey(YamlMappingNode mapping) =>
        mapping.Children.Keys.Any(key => key is YamlScalarNode { Value: "<<" });

    private static ComposeReadResult Fail(string message) =>
        new(
            new Dictionary<string, ComposeServiceInfo>(),
            [new UploadIssue("adapter_compose_unreadable", message, PackageConventions.ComposeFileName)]);
}
