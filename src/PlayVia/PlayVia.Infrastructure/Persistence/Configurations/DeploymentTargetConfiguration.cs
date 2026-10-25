using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class DeploymentTargetConfiguration
    : EntityConfiguration<DeploymentTarget>
{
    protected override void ConfigureEntity(
        EntityTypeBuilder<DeploymentTarget> builder)
    {
        builder.Property(x => x.Name)
            .HasMaxLength(160)
            .IsRequired();

        builder.HasAlternateKey(x => new
        {
            x.Id,
            x.OwnerUserId
        });

        builder.HasIndex(x => new
        {
            x.OwnerUserId,
            x.Status
        });

        builder.HasIndex(x => new
        {
            x.OwnerUserId,
            x.HostingMode
        });

        // Each user has at most one implicit Test target (the backend machine).
        builder.HasIndex(x => x.OwnerUserId)
            .IsUnique()
            .HasFilter("\"HostingMode\" = 'Test'")
            .HasDatabaseName("IX_DeploymentTargets_OwnerUserId_Test");

        builder.HasOne(x => x.HostingProvider)
            .WithMany(x => x.DeploymentTargets)
            .HasForeignKey(x => x.HostingProviderId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
