using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class ArtifactConfiguration : EntityConfiguration<Artifact>
{
    protected override void ConfigureEntity(
        EntityTypeBuilder<Artifact> builder)
    {
        builder.Property(x => x.Sha256)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.StorageKey)
            .HasMaxLength(512)
            .IsRequired();

        builder.HasIndex(x => x.Sha256)
            .IsUnique();

        builder.HasIndex(x => x.StorageKey)
            .IsUnique();
    }
}