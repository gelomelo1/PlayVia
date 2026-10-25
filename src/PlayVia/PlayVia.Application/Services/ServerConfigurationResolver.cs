using System.Text.Json;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

public sealed record ServerConfigurationResolution(
    IReadOnlyDictionary<string, string> TokenValues,
    IReadOnlyList<ServerIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}

// Validates a server configuration against the pinned version's manifest with
// the same field rules the upload smoke test uses, and produces token values.
public sealed class ServerConfigurationResolver(
    IUserManifestParser manifestParser,
    IManifestValueResolver valueResolver)
{
    public ServerConfigurationResolution Resolve(
        string userManifestJson,
        IReadOnlyDictionary<string, JsonElement> configuration)
    {
        var parsed = manifestParser.Parse(userManifestJson);
        if (!parsed.IsValid)
        {
            // A published version's manifest was validated at upload; failing
            // here means the version can no longer be configured safely.
            return new ServerConfigurationResolution(
                new Dictionary<string, string>(),
                [new ServerIssue("version_manifest_invalid", "The selected version's configuration manifest is invalid. Choose another version.")]);
        }

        var values = valueResolver.Resolve(parsed.Manifest!, configuration, ConfigurationValueContext.Server);
        return new ServerConfigurationResolution(
            values.TokenValues,
            values.Issues.Select(issue => new ServerIssue(issue.Code, issue.Message, issue.Property)).ToArray());
    }
}
