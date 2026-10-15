using PlayVia.Domain.Entities;

namespace PlayVia.Application.Dtos.Games;

public sealed record GameCatalogEntry(
    Game Game,
    int OfficialDefinitionCount,
    int CommunityDefinitionCount);
