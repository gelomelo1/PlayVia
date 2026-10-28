using System;
using Microsoft.AspNetCore.Identity;

namespace PlayVia.Domain.Entities;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public ApplicationUser()
    {
        Id = Guid.CreateVersion7();
    }

    public string DisplayName { get; set; } = string.Empty;

    public string NormalizedDisplayName { get; set; } = string.Empty;

    public Guid? CompletedRegistrationId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
        = DateTimeOffset.UtcNow;

    public ICollection<Game> CreatedGames { get; set; } = [];
    public ICollection<Game> ModifiedGames { get; set; } = [];
    public ICollection<ServerDefinition> CreatedServerDefinitions { get; set; } = [];
    public ICollection<ServerDefinition> ModifiedServerDefinitions { get; set; } = [];
    public ICollection<ServerDefinitionVersion> CreatedServerDefinitionVersions { get; set; } = [];
    public ICollection<ServerDefinitionVersion> ModifiedServerDefinitionVersions { get; set; } = [];
    public ICollection<Artifact> CreatedArtifacts { get; set; } = [];
    public ICollection<Artifact> ModifiedArtifacts { get; set; } = [];
    public ICollection<DeploymentTarget> CreatedDeploymentTargets { get; set; } = [];
    public ICollection<DeploymentTarget> ModifiedDeploymentTargets { get; set; } = [];
    public ICollection<Agent> CreatedAgents { get; set; } = [];
    public ICollection<Agent> ModifiedAgents { get; set; } = [];
    public ICollection<ServerInstance> CreatedServerInstances { get; set; } = [];
    public ICollection<ServerInstance> ModifiedServerInstances { get; set; } = [];
    public ICollection<ServerOperation> CreatedServerOperations { get; set; } = [];
    public ICollection<ServerOperation> ModifiedServerOperations { get; set; } = [];
    public ICollection<Secret> CreatedSecrets { get; set; } = [];
    public ICollection<Secret> ModifiedSecrets { get; set; } = [];
    public ICollection<ServerDefinitionVersionFile> CreatedServerDefinitionVersionFiles { get; set; } = [];
    public ICollection<ServerDefinitionVersionFile> ModifiedServerDefinitionVersionFiles { get; set; } = [];
    public ICollection<VersionUploadOperation> CreatedVersionUploadOperations { get; set; } = [];
    public ICollection<VersionUploadOperation> ModifiedVersionUploadOperations { get; set; } = [];
    public ICollection<VersionUploadOperation> OwnedVersionUploadOperations { get; set; } = [];
    public ICollection<HostingProvider> CreatedHostingProviders { get; set; } = [];
    public ICollection<HostingProvider> ModifiedHostingProviders { get; set; } = [];
    public ICollection<ServerDraft> CreatedServerDrafts { get; set; } = [];
    public ICollection<ServerDraft> ModifiedServerDrafts { get; set; } = [];
    public ICollection<ServerDraft> OwnedServerDrafts { get; set; } = [];
    public ICollection<GameAdapter> CreatedGameAdapters { get; set; } = [];
    public ICollection<GameAdapter> ModifiedGameAdapters { get; set; } = [];
    public ICollection<AdapterFeature> CreatedAdapterFeatures { get; set; } = [];
    public ICollection<AdapterFeature> ModifiedAdapterFeatures { get; set; } = [];
    public ICollection<ServerDefinitionVersionFeature> CreatedServerDefinitionVersionFeatures { get; set; } = [];
    public ICollection<ServerDefinitionVersionFeature> ModifiedServerDefinitionVersionFeatures { get; set; } = [];
    public ICollection<ServerBackup> CreatedServerBackups { get; set; } = [];
    public ICollection<ServerBackup> ModifiedServerBackups { get; set; } = [];
    public ICollection<ServerDefinition> OwnedServerDefinitions { get; set; } = [];
    public ICollection<DeploymentTarget> OwnedDeploymentTargets { get; set; } = [];
    public ICollection<ServerInstance> OwnedServerInstances { get; set; } = [];
    public ICollection<Secret> OwnedSecrets { get; set; } = [];
    public ICollection<ServerOperation> RequestedOperations { get; set; } = [];
}
