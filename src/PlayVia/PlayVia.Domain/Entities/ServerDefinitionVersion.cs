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

    // Validated monitoring adapter selection and settings; separate from the
    // user-editable configuration in UserManifestJson. Null: no game monitor.
    public string? MonitoringConfigurationJson { get; set; }

    // Adapter selection, runtime compatibility metadata and declared features,
    // normalized by the adapter at upload. Null: no adapter (features unknown).
    public Guid? GameAdapterId { get; set; }
    public string? AdapterConfigurationJson { get; set; }
    public DateTimeOffset? FeaturesVerifiedAt { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }

    public ServerDefinition ServerDefinition { get; set; } = null!;
    public GameAdapter? GameAdapter { get; set; }
    public ICollection<ServerDefinitionVersionFeature> Features { get; set; } = [];
    public ICollection<ServerDefinitionVersionFile> Files { get; set; } = [];
    public ICollection<ServerInstance> ServerInstances { get; set; } = [];
    public ICollection<ServerDraft> ServerDrafts { get; set; } = [];
}
