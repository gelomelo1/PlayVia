using Mapster;
using PlayVia.Application.Dtos.Games;

namespace PlayVia.Application.Mappings;

public static class GameMappings
{
    private static readonly TypeAdapterConfig Config = CreateConfig();

    public static GameSummaryDto ToSummary(
        GameCatalogEntry game,
        ExternalGameMetadata? metadata) =>
        new GameSummaryMappingSource(game, metadata).Adapt<GameSummaryDto>(Config);

    public static GameDetailsDto ToDetails(
        GameDetailsCatalogEntry game,
        ExternalGameMetadata? metadata) =>
        new GameDetailsMappingSource(game, metadata).Adapt<GameDetailsDto>(Config);

    private static TypeAdapterConfig CreateConfig()
    {
        var config = new TypeAdapterConfig();
        config.NewConfig<GameSummaryMappingSource, GameSummaryDto>()
            .Map(destination => destination.Id, source => source.Game.Id)
            .Map(
                destination => destination.Name,
                source => source.Metadata == null
                    ? string.Empty
                    : source.Metadata.Name ?? string.Empty)
            .Map(
                destination => destination.Description,
                source => source.Metadata == null
                    ? string.Empty
                    : source.Metadata.Description ?? string.Empty)
            .Map(destination => destination.Tags, source => MapTags(source.Metadata))
            .Map(
                destination => destination.CoverImage,
                source => source.Metadata == null
                    ? string.Empty
                    : source.Metadata.CoverImage ?? string.Empty)
            .Map(
                destination => destination.BannerImage,
                source => source.Metadata == null
                    ? string.Empty
                    : source.Metadata.BannerImage ?? string.Empty)
            .Map(destination => destination.Versions, source => source.Game.Versions)
            .Map(
                destination => destination.SupportedGameVersions,
                source => source.Game.SupportedGameVersions)
            .Map(
                destination => destination.Genre,
                source => source.Metadata == null
                    ? string.Empty
                    : source.Metadata.Genre ?? string.Empty)
            .Map(destination => destination.OfficialDefinitionCount, source => source.Game.OfficialDefinitionCount)
            .Map(destination => destination.CommunityDefinitionCount, source => source.Game.CommunityDefinitionCount);

        config.NewConfig<GameDetailsMappingSource, GameDetailsDto>()
            .Map(destination => destination.Id, source => source.Game.Game.Id)
            .Map(
                destination => destination.Name,
                source => source.Metadata == null
                    ? string.Empty
                    : source.Metadata.Name ?? string.Empty)
            .Map(
                destination => destination.Description,
                source => source.Metadata == null
                    ? string.Empty
                    : source.Metadata.Description ?? string.Empty)
            .Map(destination => destination.Tags, source => MapTags(source.Metadata))
            .Map(
                destination => destination.CoverImage,
                source => source.Metadata == null
                    ? string.Empty
                    : source.Metadata.CoverImage ?? string.Empty)
            .Map(
                destination => destination.BannerImage,
                source => source.Metadata == null
                    ? string.Empty
                    : source.Metadata.BannerImage ?? string.Empty)
            .Map(
                destination => destination.Genre,
                source => source.Metadata == null
                    ? string.Empty
                    : source.Metadata.Genre ?? string.Empty)
            .Map(
                destination => destination.SupportedGameVersions,
                source => source.Game.Game.SupportedGameVersions)
            .Map(
                destination => destination.OfficialDefinitionCount,
                source => source.Game.Game.OfficialDefinitionCount)
            .Map(
                destination => destination.CommunityDefinitionCount,
                source => source.Game.Game.CommunityDefinitionCount)
            .Map(destination => destination.ServerDefinitions, source => source.Game.ServerDefinitions);

        config.NewConfig<ServerDefinitionCatalogEntry, ServerDefinitionSummaryDto>();
        config.NewConfig<PublishedVersionCatalogEntry, PublishedVersionSummaryDto>();

        return config;
    }

    private static IReadOnlyList<string> MapTags(ExternalGameMetadata? metadata) =>
        (metadata?.Tags ?? [])
        .Where(tag => !string.IsNullOrWhiteSpace(tag))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Take(5)
        .ToArray();

    private sealed record GameSummaryMappingSource(
        GameCatalogEntry Game,
        ExternalGameMetadata? Metadata);

    private sealed record GameDetailsMappingSource(
        GameDetailsCatalogEntry Game,
        ExternalGameMetadata? Metadata);
}
