using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Games;

public sealed record GameCatalogEntry(
    Guid Id,
    string ExternalProvider,
    string ExternalGameId,
    int OfficialDefinitionCount,
    int CommunityDefinitionCount,
    IReadOnlyList<string> Versions);

public sealed record GameDetailsCatalogEntry(
    GameCatalogEntry Game,
    IReadOnlyList<ServerDefinitionCatalogEntry> ServerDefinitions);

public sealed record ServerDefinitionCatalogEntry(
    Guid Id,
    string Name,
    string Description,
    string Publisher,
    PublisherType PublisherType,
    ServerDefinitionStatus Status,
    ServerDefinitionVisibility Visibility,
    int PublishedVersionsCount,
    PublishedVersionCatalogEntry? LatestPublishedVersion);

public sealed record PublishedVersionCatalogEntry(
    Guid Id,
    string Version,
    DateTimeOffset PublishedAt);
