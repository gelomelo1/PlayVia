using System.Text;
using System.Text.RegularExpressions;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Domain.Validations;

namespace PlayVia.Application.Validations;

// Cheap, synchronous checks of a version upload request (pipeline stage 1).
public static partial class VersionUploadRequestValidator
{
    public const int MaxVersionLength = 64;
    public const int MaxChangeNotesLength = 20000;

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._+-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugPattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceNamePattern();

    [GeneratedRegex("^/[A-Za-z0-9._~!$&'()*+,;=:@%/-]{0,199}$", RegexOptions.CultureInvariant)]
    private static partial Regex HttpPathPattern();

    public static IReadOnlyList<UploadIssue> Validate(
        VersionUploadRequest request,
        PackageLimits limits,
        SmokeTestPolicy smokePolicy)
    {
        var issues = new List<UploadIssue>();

        if (request.OwnerUserId == Guid.Empty)
        {
            issues.Add(new("owner_required", "The uploading user is required.", Property: "ownerUserId"));
        }

        if (request.ServerDefinitionId is null == (request.NewServerDefinition is null))
        {
            issues.Add(new(
                "target_required",
                "Provide either an existing server definition or the data of a new one.",
                Property: "serverDefinitionId"));
        }

        if (request.NewServerDefinition is { } definition)
        {
            ValidateNewDefinition(definition, issues);
        }

        if (string.IsNullOrWhiteSpace(request.Version) ||
            request.Version.Length > MaxVersionLength ||
            !VersionPattern().IsMatch(request.Version))
        {
            issues.Add(new(
                "version_invalid",
                $"The version label must be 1-{MaxVersionLength} characters of letters, digits, '.', '_', '+' or '-' and start with a letter or digit.",
                Property: "version"));
        }

        if (request.ChangeNotes is null || request.ChangeNotes.Length > MaxChangeNotesLength)
        {
            issues.Add(new(
                "change_notes_invalid",
                $"Change notes may be at most {MaxChangeNotesLength} characters long.",
                Property: "changeNotes"));
        }

        if (string.IsNullOrWhiteSpace(request.UserManifestJson))
        {
            issues.Add(new("manifest_required", "The user manifest is required.", Property: "userManifestJson"));
        }
        else if (Encoding.UTF8.GetByteCount(request.UserManifestJson) > limits.MaxManifestBytes)
        {
            issues.Add(new(
                "manifest_too_large",
                $"The user manifest exceeds the {limits.MaxManifestBytes} byte limit.",
                Property: "userManifestJson"));
        }

        ValidateArchive(request.Archive, limits, issues);
        ValidateSmokeTest(request.SmokeTest, smokePolicy, issues);
        return issues;
    }

    private static void ValidateNewDefinition(
        NewServerDefinitionData definition,
        List<UploadIssue> issues)
    {
        if (definition.GameId == Guid.Empty)
        {
            issues.Add(new("game_required", "The game is required.", Property: "newServerDefinition.gameId"));
        }

        if (string.IsNullOrWhiteSpace(definition.Name) || definition.Name.Length > 160)
        {
            issues.Add(new(
                "definition_name_invalid",
                "The server definition name must be 1-160 characters.",
                Property: "newServerDefinition.name"));
        }

        if (string.IsNullOrEmpty(definition.Slug) ||
            definition.Slug.Length > 120 ||
            !SlugPattern().IsMatch(definition.Slug))
        {
            issues.Add(new(
                "definition_slug_invalid",
                "The slug must be 1-120 lowercase letters, digits or single hyphens.",
                Property: "newServerDefinition.slug"));
        }

        if (definition.Description is null || definition.Description.Length > 10000)
        {
            issues.Add(new(
                "definition_description_invalid",
                "The description may be at most 10000 characters long.",
                Property: "newServerDefinition.description"));
        }
    }

    private static void ValidateArchive(
        Stream? archive,
        PackageLimits limits,
        List<UploadIssue> issues)
    {
        if (archive is null || !archive.CanRead || !archive.CanSeek)
        {
            issues.Add(new(
                "archive_unavailable",
                "A readable, seekable package archive stream is required.",
                Property: "archive"));
            return;
        }

        if (archive.Length == 0)
        {
            issues.Add(new("archive_empty", "The package archive is empty.", Property: "archive"));
        }
        else if (archive.Length > limits.MaxArchiveBytes)
        {
            issues.Add(new(
                "archive_too_large",
                $"The package archive exceeds the {limits.MaxArchiveBytes} byte limit.",
                Property: "archive"));
        }
    }

    private static void ValidateSmokeTest(
        SmokeTestConfiguration? smokeTest,
        SmokeTestPolicy policy,
        List<UploadIssue> issues)
    {
        if (smokeTest?.Values is null || smokeTest.Probe is null)
        {
            issues.Add(new(
                "smoke_test_required",
                "Smoke-test configuration values and a readiness probe are required.",
                Property: "smokeTest"));
            return;
        }

        var probe = smokeTest.Probe;
        if (!Enum.IsDefined(probe.Kind))
        {
            issues.Add(new("probe_invalid", "The readiness probe kind is not supported.", Property: "smokeTest.probe.kind"));
        }

        if (string.IsNullOrEmpty(probe.Service) || !ServiceNamePattern().IsMatch(probe.Service))
        {
            issues.Add(new("probe_invalid", "The probe service name is invalid.", Property: "smokeTest.probe.service"));
        }

        if (probe.Kind is ReadinessProbeKind.Tcp or ReadinessProbeKind.Http &&
            probe.ContainerPort is not (>= 1 and <= 65535))
        {
            issues.Add(new("probe_invalid", "TCP and HTTP probes need a container port between 1 and 65535.", Property: "smokeTest.probe.containerPort"));
        }

        if (probe.Kind == ReadinessProbeKind.Http)
        {
            if (probe.HttpPath is null || !HttpPathPattern().IsMatch(probe.HttpPath))
            {
                issues.Add(new("probe_invalid", "The HTTP probe path is invalid.", Property: "smokeTest.probe.httpPath"));
            }

            if (probe.ExpectedHttpStatus is < 100 or > 599)
            {
                issues.Add(new("probe_invalid", "The expected HTTP status is invalid.", Property: "smokeTest.probe.expectedHttpStatus"));
            }
        }

        if (probe.Timeout is { } timeout &&
            (timeout <= TimeSpan.Zero || timeout > policy.MaxReadinessTimeout))
        {
            issues.Add(new(
                "probe_invalid",
                "The probe timeout is outside the permitted range.",
                Property: "smokeTest.probe.timeout"));
        }
    }
}
