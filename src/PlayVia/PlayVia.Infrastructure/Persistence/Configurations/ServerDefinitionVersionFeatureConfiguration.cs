using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class ServerDefinitionVersionFeatureConfiguration
    : EntityConfiguration<ServerDefinitionVersionFeature>
{
    protected override void ConfigureEntity(EntityTypeBuilder<ServerDefinitionVersionFeature> builder)
    {
        builder.Property(x => x.Reason)
            .HasMaxLength(1000)
            .IsRequired();

        builder.HasIndex(x => new
        {
            x.ServerDefinitionVersionId,
            x.AdapterFeatureId
        }).IsUnique();

        // Verification results belong to (and are frozen with) their version.
        builder.HasOne(x => x.ServerDefinitionVersion)
            .WithMany(x => x.Features)
            .HasForeignKey(x => x.ServerDefinitionVersionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.AdapterFeature)
            .WithMany(x => x.VersionFeatures)
            .HasForeignKey(x => x.AdapterFeatureId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
