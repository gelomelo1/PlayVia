using PlayVia.Domain.Enums;

namespace PlayVia.Application.Dtos.Games;

public sealed record GameDetailsDto(
    Guid Id,
    string Name,
    string Description,
    IReadOnlyList<string> Tags,
    string CoverImage,
    string BannerImage,
    string Genre,
    IReadOnlyList<string> SupportedGameVersions,
    int OfficialDefinitionCount,
    int CommunityDefinitionCount,
    IReadOnlyList<ServerDefinitionSummaryDto> ServerDefinitions);

public sealed record ServerDefinitionSummaryDto(
    Guid Id,
    string Name,
    string Description,
    string Publisher,
    PublisherType PublisherType,
    ServerDefinitionStatus Status,
    ServerDefinitionVisibility Visibility,
    int PublishedVersionsCount,
    IReadOnlyList<string> SupportedGameVersions,
    IReadOnlyList<string> Tags,
    PublishedVersionSummaryDto? LatestPublishedVersion);

public sealed record PublishedVersionSummaryDto(
    Guid Id,
    string Version,
    DateTimeOffset PublishedAt);
