using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class ServerInstanceConfiguration
    : EntityConfiguration<ServerInstance>
{
    protected override void ConfigureEntity(
        EntityTypeBuilder<ServerInstance> builder)
    {
        builder.Property(x => x.Name)
            .HasMaxLength(160)
            .IsRequired();

        builder.Property(x => x.RuntimeId)
            .HasMaxLength(256);

        builder.HasIndex(x => new
        {
            x.OwnerUserId,
            x.DeletedAt
        });

        builder.HasIndex(x => new
        {
            x.DeploymentTargetId,
            x.RuntimeState
        });

        builder.HasOne(x => x.ServerDefinitionVersion)
            .WithMany(x => x.ServerInstances)
            .HasForeignKey(x => x.ServerDefinitionVersionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.DeploymentTarget)
            .WithMany(x => x.ServerInstances)
            .HasForeignKey(x => new
            {
                x.DeploymentTargetId,
                x.OwnerUserId
            })
            .HasPrincipalKey(x => new
            {
                x.Id,
                x.OwnerUserId
            })
            .OnDelete(DeleteBehavior.Restrict);
    }
}