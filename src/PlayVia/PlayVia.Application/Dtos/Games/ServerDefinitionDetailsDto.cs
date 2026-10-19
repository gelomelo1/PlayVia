using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Games;

/// <summary>Public details and deployable versions for one server definition.</summary>
public sealed record ServerDefinitionDetailsDto(
    Guid Id,
    Guid GameId,
    string Name,
    string Description,
    string Publisher,
    PublisherType PublisherType,
    ServerDefinitionStatus Status,
    ServerDefinitionVisibility Visibility,
    IReadOnlyList<string> SupportedGameVersions,
    IReadOnlyList<ServerDefinitionVersionDetailsDto> Versions,
    ServerDefinitionGameDto Game);

/// <summary>Game catalog information used by the server definition page.</summary>
public sealed record ServerDefinitionGameDto(
    Guid Id,
    string Name,
    string BannerImage);

/// <summary>A published, deployable server definition version.</summary>
public sealed record ServerDefinitionVersionDetailsDto(
    Guid Id,
    string Version,
    string Description,
    ServerDefinitionVersionStatus Status,
    DateTimeOffset PublishedAt,
    int ManifestSchemaVersion,
    IReadOnlyList<string> Tags,
    bool IsDeployable);

public sealed record ServerDefinitionDetailsEntry(
    Guid Id,
    Guid GameId,
    string GameExternalProvider,
    string GameExternalId,
    string Name,
    string Description,
    string Publisher,
    PublisherType PublisherType,
    ServerDefinitionStatus Status,
    ServerDefinitionVisibility Visibility,
    IReadOnlyList<ServerDefinitionVersionDetailsEntry> Versions);

public sealed record ServerDefinitionVersionDetailsEntry(
    Guid Id,
    string Version,
    string Description,
    ServerDefinitionVersionStatus Status,
    DateTimeOffset PublishedAt,
    int ManifestSchemaVersion,
    IReadOnlyList<string> Tags);
