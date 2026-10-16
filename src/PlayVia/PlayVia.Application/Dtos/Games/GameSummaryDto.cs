namespace PlayVia.Application.Dtos.Games;

public sealed record GameSummaryDto(
    Guid Id,
    string Name,
    string Description,
    IReadOnlyList<string> Tags,
    string CoverImage,
    string BannerImage,
    IReadOnlyList<string> Versions,
    string Genre,
    int OfficialDefinitionCount,
    int CommunityDefinitionCount);
