namespace PlayVia.Application.Dtos.Games;

/// <summary>Represents a game available in the public game catalog.</summary>
public sealed record GameDto(
    string Id,
    string Name,
    string Description,
    IReadOnlyList<string> Tags,
    string CoverImage,
    string BannerImage,
    IReadOnlyList<string> Versions,
    string Genre,
    int OfficialDefinitionCount,
    int CommunityDefinitionCount);
