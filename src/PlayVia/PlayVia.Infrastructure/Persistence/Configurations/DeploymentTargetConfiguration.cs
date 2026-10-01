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
    }
}