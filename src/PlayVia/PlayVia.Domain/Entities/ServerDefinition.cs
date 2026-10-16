using System;
using PlayVia.Domain.Interfaces;
using PlayVia.Domain.Enums;

namespace PlayVia.Domain.Entities;

public sealed class ServerDefinition : Entity, IOwnedEntity
{
    public Guid OwnerUserId { get; set; }
    public Guid GameId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public PublisherType PublisherType { get; set; }
        = PublisherType.Community;

    public ServerDefinitionVisibility Visibility { get; set; }
        = ServerDefinitionVisibility.Private;

    public ServerDefinitionStatus Status { get; set; }
        = ServerDefinitionStatus.Draft;

    public ApplicationUser OwnerUser { get; set; } = null!;
    public Game Game { get; set; } = null!;
    public ICollection<ServerDefinitionVersion> Versions { get; set; } = [];
}
