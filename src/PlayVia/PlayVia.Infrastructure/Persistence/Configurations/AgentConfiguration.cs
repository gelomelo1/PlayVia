using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class AgentConfiguration : EntityConfiguration<Agent>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Agent> builder)
    {
        builder.Property(x => x.Name)
            .HasMaxLength(160)
            .IsRequired();

        builder.Property(x => x.TokenHash)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.Version)
            .HasMaxLength(64);

        builder.HasIndex(x => x.TokenHash)
            .IsUnique();

        builder.HasOne(x => x.DeploymentTarget)
            .WithOne(x => x.Agent)
            .HasForeignKey<Agent>(x => x.DeploymentTargetId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}