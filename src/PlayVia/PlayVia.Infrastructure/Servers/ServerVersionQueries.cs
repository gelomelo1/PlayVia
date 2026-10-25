using System.Linq.Expressions;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Enums;

namespace PlayVia.Infrastructure.Servers;

internal static class ServerVersionQueries
{
    // A version an owner may use for a new server: published with content and
    // a resolved manifest, of an active game, in a published definition that
    // is public, unlisted, or the owner's own.
    public static Expression<Func<ServerDefinitionVersion, bool>> Launchable(Guid ownerUserId) =>
        version =>
            version.Status == ServerDefinitionVersionStatus.Published &&
            version.PublishedAt != null &&
            version.ResolvedManifestJson != null &&
            version.Files.Any() &&
            version.ServerDefinition.Game.IsActive &&
            version.ServerDefinition.Status == ServerDefinitionStatus.Published &&
            (version.ServerDefinition.Visibility != ServerDefinitionVisibility.Private ||
             version.ServerDefinition.OwnerUserId == ownerUserId);
}
