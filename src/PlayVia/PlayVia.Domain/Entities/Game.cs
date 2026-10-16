
namespace PlayVia.Domain.Entities;

public sealed class Game : Entity
{
    public string ExternalProvider { get; set; } = "igdb";
    public string ExternalGameId { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public ICollection<ServerDefinition> ServerDefinitions { get; set; } = [];
}
