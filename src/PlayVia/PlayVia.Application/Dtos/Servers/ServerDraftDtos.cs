using System.Text.Json;
using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Servers;

/// <summary>Creates or replaces a Create Server wizard draft.</summary>
public sealed record SaveServerDraftRequest(
    Guid ServerDefinitionVersionId,
    string Name,
    IReadOnlyDictionary<string, JsonElement>? Configuration,
    HostingMode HostingMode,
    Guid? DeploymentTargetId = null,
    Guid? HostingProviderId = null);

/// <summary>Launches a draft through the normal creation workflow.</summary>
public sealed record LaunchServerDraftRequest(string? IdempotencyKey = null);

public sealed record ServerDraftDto(
    Guid Id,
    string Name,
    ServerGameDto Game,
    ServerDefinitionInfoDto Definition,
    IReadOnlyDictionary<string, JsonElement> Configuration,
    HostingMode HostingMode,
    Guid? DeploymentTargetId,
    Guid? HostingProviderId,
    // False when the referenced version can no longer be used for new servers.
    bool IsLaunchable,
    string? LaunchBlockedReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
