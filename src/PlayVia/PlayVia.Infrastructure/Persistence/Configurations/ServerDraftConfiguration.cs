using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class ServerDraftConfiguration
    : EntityConfiguration<ServerDraft>
{
    protected override void ConfigureEntity(
        EntityTypeBuilder<ServerDraft> builder)
    {
        builder.Property(x => x.Name)
            .HasMaxLength(160)
            .IsRequired();

        builder.HasIndex(x => new
        {
            x.OwnerUserId,
            x.CreatedAt
        });

        builder.HasOne(x => x.ServerDefinitionVersion)
            .WithMany(x => x.ServerDrafts)
            .HasForeignKey(x => x.ServerDefinitionVersionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.HostingProvider)
            .WithMany()
            .HasForeignKey(x => x.HostingProviderId)
            .OnDelete(DeleteBehavior.Restrict);

        // A draft may only reference a deployment target of its own owner.
        builder.HasOne<DeploymentTarget>()
            .WithMany()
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
