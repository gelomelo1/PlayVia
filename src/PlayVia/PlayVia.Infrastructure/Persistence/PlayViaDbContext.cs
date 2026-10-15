using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using PlayVia.Domain.Entities;

using PlayVia.Infrastructure.Persistence.Configurations;

namespace PlayVia.Infrastructure.Persistence;

public sealed class PlayViaDbContext(
    DbContextOptions<PlayViaDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Game> Games => Set<Game>();

    public DbSet<ServerDefinition> ServerDefinitions
        => Set<ServerDefinition>();

    public DbSet<ServerDefinitionVersion> ServerDefinitionVersions
        => Set<ServerDefinitionVersion>();

    public DbSet<Artifact> Artifacts => Set<Artifact>();

    public DbSet<DeploymentTarget> DeploymentTargets
        => Set<DeploymentTarget>();

    public DbSet<Agent> Agents => Set<Agent>();

    public DbSet<ServerInstance> ServerInstances
        => Set<ServerInstance>();

    public DbSet<ServerOperation> ServerOperations
        => Set<ServerOperation>();

    public DbSet<Secret> Secrets => Set<Secret>();

    public DbSet<PendingRegistration> PendingRegistrations => Set<PendingRegistration>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Először az Identity alapmodellje.
        base.OnModelCreating(modelBuilder);

        // Utána a saját konfigurációink.
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(GameConfiguration).Assembly);

        modelBuilder.ApplyConfigurationsFromAssembly(
typeof(AgentConfiguration).Assembly);

        modelBuilder.ApplyConfigurationsFromAssembly(
typeof(ApplicationUserConfiguration).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(PendingRegistrationConfiguration).Assembly);

        modelBuilder.ApplyConfigurationsFromAssembly(
typeof(ArtifactConfiguration).Assembly);

        modelBuilder.ApplyConfigurationsFromAssembly(
typeof(DeploymentTargetConfiguration).Assembly);

        modelBuilder.ApplyConfigurationsFromAssembly(
typeof(SecretConfiguration).Assembly);

        modelBuilder.ApplyConfigurationsFromAssembly(
typeof(ServerDefinitionConfiguration).Assembly);

        modelBuilder.ApplyConfigurationsFromAssembly(
typeof(ServerDefinitionVersionConfiguration).Assembly);

        modelBuilder.ApplyConfigurationsFromAssembly(
typeof(ServerInstanceConfiguration).Assembly);

        modelBuilder.ApplyConfigurationsFromAssembly(
typeof(ServerOperationConfiguration).Assembly);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampEntities();

        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        StampEntities();

        return base.SaveChangesAsync(
            acceptAllChangesOnSuccess,
            cancellationToken);
    }

    private void StampEntities()
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var entry in ChangeTracker.Entries<Entity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.UpdatedAt = null;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.CreatedAt =
                    entry.Property(x => x.CreatedAt).OriginalValue;

                entry.Property(x => x.CreatedAt).IsModified = false;
                entry.Entity.UpdatedAt = now;
            }
        }
    }
}
