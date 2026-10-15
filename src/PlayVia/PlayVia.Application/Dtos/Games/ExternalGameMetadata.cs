namespace PlayVia.Application.Dtos.Games;

public sealed record ExternalGameMetadata(
    string? Name,
    string? Description,
    IReadOnlyList<string>? Tags,
    string? CoverImage,
    string? BannerImage,
    string? Genre);
