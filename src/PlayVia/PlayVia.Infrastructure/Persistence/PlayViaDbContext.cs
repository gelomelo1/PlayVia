using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.ValueGeneration;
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

    public DbSet<ServerDefinitionVersionFile> ServerDefinitionVersionFiles
        => Set<ServerDefinitionVersionFile>();

    public DbSet<VersionUploadOperation> VersionUploadOperations
        => Set<VersionUploadOperation>();

    public DbSet<HostingProvider> HostingProviders
        => Set<HostingProvider>();

    public DbSet<DeploymentTarget> DeploymentTargets
        => Set<DeploymentTarget>();

    public DbSet<Agent> Agents => Set<Agent>();

    public DbSet<ServerInstance> ServerInstances
        => Set<ServerInstance>();

    public DbSet<ServerOperation> ServerOperations
        => Set<ServerOperation>();

    public DbSet<ServerDraft> ServerDrafts => Set<ServerDraft>();

    public DbSet<Secret> Secrets => Set<Secret>();

    public DbSet<GameAdapter> GameAdapters => Set<GameAdapter>();

    public DbSet<AdapterFeature> AdapterFeatures => Set<AdapterFeature>();

    public DbSet<ServerDefinitionVersionFeature> ServerDefinitionVersionFeatures
        => Set<ServerDefinitionVersionFeature>();

    public DbSet<ServerMetricSample> ServerMetricSamples => Set<ServerMetricSample>();

    public DbSet<ServerBackup> ServerBackups => Set<ServerBackup>();

    public DbSet<PendingRegistration> PendingRegistrations => Set<PendingRegistration>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Először az Identity alapmodellje.
        base.OnModelCreating(modelBuilder);

        // Utána a saját konfigurációink.
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(PlayViaDbContext).Assembly);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var primaryKey = entityType.FindPrimaryKey();
            if (primaryKey is not { Properties.Count: 1 } ||
                primaryKey.Properties[0].ClrType != typeof(Guid))
            {
                continue;
            }

            modelBuilder.Entity(entityType.ClrType)
                .Property<Guid>(primaryKey.Properties[0].Name)
                .HasValueGenerator<UuidV7ValueGenerator>()
                .HasDefaultValueSql("uuidv7()")
                .ValueGeneratedOnAdd();
        }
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

public sealed class UuidV7ValueGenerator : ValueGenerator<Guid>
{
    public override Guid Next(EntityEntry entry) => Guid.CreateVersion7();

    public override bool GeneratesTemporaryValues => false;
}
