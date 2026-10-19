using System;
using PlayVia.Domain.Enums;

namespace PlayVia.Domain.Entities;

public sealed class ServerDefinitionVersion : Entity
{
    public Guid ServerDefinitionId { get; set; }

    public string Version { get; set; } = string.Empty;
    public string ChangeNotes { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = [];

    public int ManifestSchemaVersion { get; set; } = 1;

    public ServerDefinitionVersionStatus Status { get; set; }
        = ServerDefinitionVersionStatus.Draft;

    public string UserManifestJson { get; set; } = "{}";
    public string? ResolvedManifestJson { get; set; }

    public Guid? ArtifactId { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }

    public ServerDefinition ServerDefinition { get; set; } = null!;
    public Artifact? Artifact { get; set; }
    public ICollection<ServerInstance> ServerInstances { get; set; } = [];
}
