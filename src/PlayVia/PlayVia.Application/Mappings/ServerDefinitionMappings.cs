using Mapster;
using PlayVia.Application.Dtos.Games;
using PlayVia.Domain.Validations;

namespace PlayVia.Application.Mappings;

public static class ServerDefinitionMappings
{
    private static readonly TypeAdapterConfig Config = CreateConfig();

    public static ServerDefinitionDetailsDto ToDetails(
        ServerDefinitionDetailsEntry definition,
        ExternalGameMetadata? metadata) =>
        new ServerDefinitionDetailsMappingSource(definition, metadata)
            .Adapt<ServerDefinitionDetailsDto>(Config);

    private static TypeAdapterConfig CreateConfig()
    {
        var config = new TypeAdapterConfig();
        config.NewConfig<ServerDefinitionDetailsMappingSource, ServerDefinitionDetailsDto>()
            .Map(destination => destination.Id, source => source.Definition.Id)
            .Map(destination => destination.GameId, source => source.Definition.GameId)
            .Map(destination => destination.Name, source => source.Definition.Name)
            .Map(destination => destination.Description, source => source.Definition.Description)
            .Map(destination => destination.Publisher, source => source.Definition.Publisher)
            .Map(destination => destination.PublisherType, source => source.Definition.PublisherType)
            .Map(destination => destination.Status, source => source.Definition.Status)
            .Map(destination => destination.Visibility, source => source.Definition.Visibility)
            .Map(
                destination => destination.SupportedGameVersions,
                source => GameVersionTagPolicy.ExtractGameVersions(
                    source.Definition.Versions.SelectMany(version => version.Tags)))
            .Map(destination => destination.Versions, source => source.Definition.Versions)
            .Map(
                destination => destination.Game,
                source => new ServerDefinitionGameDto(
                    source.Definition.GameId,
                    source.Metadata == null
                        ? string.Empty
                        : source.Metadata.Name ?? string.Empty,
                    source.Metadata == null
                        ? string.Empty
                        : source.Metadata.BannerImage ?? string.Empty));

        config.NewConfig<
                ServerDefinitionVersionDetailsEntry,
                ServerDefinitionVersionDetailsDto>()
            .Map(
                destination => destination.Tags,
                source => GameVersionTagPolicy.NormalizeTags(source.Tags))
            .Map(destination => destination.IsDeployable, _ => true);

        return config;
    }

    private sealed record ServerDefinitionDetailsMappingSource(
        ServerDefinitionDetailsEntry Definition,
        ExternalGameMetadata? Metadata);
}
