using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Validations;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class ServerDefinitionVersionFileConfiguration
    : EntityConfiguration<ServerDefinitionVersionFile>
{
    protected override void ConfigureEntity(
        EntityTypeBuilder<ServerDefinitionVersionFile> builder)
    {
        builder.Property(x => x.Path)
            .HasMaxLength(PackagePathPolicy.MaxPathLength)
            .IsRequired();

        builder.HasIndex(x => new
        {
            x.ServerDefinitionVersionId,
            x.Path
        }).IsUnique();

        builder.HasIndex(x => x.ArtifactId);

        builder.HasOne(x => x.ServerDefinitionVersion)
            .WithMany(x => x.Files)
            .HasForeignKey(x => x.ServerDefinitionVersionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Artifact)
            .WithMany(x => x.VersionFiles)
            .HasForeignKey(x => x.ArtifactId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
