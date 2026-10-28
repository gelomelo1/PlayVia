using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class ServerDefinitionVersionConfiguration
    : EntityConfiguration<ServerDefinitionVersion>
{
    protected override void ConfigureEntity(
        EntityTypeBuilder<ServerDefinitionVersion> builder)
    {
        builder.Property(x => x.Version)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.ChangeNotes)
            .HasColumnType("text")
            .IsRequired();

        builder.Property(x => x.Tags)
            .HasColumnType("text[]")
            .HasDefaultValueSql("ARRAY[]::text[]")
            .IsRequired();

        builder.HasIndex(x => new
        {
            x.ServerDefinitionId,
            x.Version
        }).IsUnique();

        builder.HasOne(x => x.GameAdapter)
            .WithMany(x => x.ServerDefinitionVersions)
            .HasForeignKey(x => x.GameAdapterId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ServerDefinition)
            .WithMany(x => x.Versions)
            .HasForeignKey(x => x.ServerDefinitionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}