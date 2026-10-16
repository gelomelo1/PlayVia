using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class ServerDefinitionConfiguration
    : EntityConfiguration<ServerDefinition>
{
    protected override void ConfigureEntity(
        EntityTypeBuilder<ServerDefinition> builder)
    {
        builder.Property(x => x.Name)
            .HasMaxLength(160)
            .IsRequired();

        builder.Property(x => x.Slug)
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasMaxLength(10000)
            .IsRequired();

        builder.HasIndex(x => new
        {
            x.OwnerUserId,
            x.Slug
        }).IsUnique();

        builder.HasIndex(x => new
        {
            x.GameId,
            x.Status,
            x.Visibility
        });

        builder.HasOne(x => x.Game)
            .WithMany(x => x.ServerDefinitions)
            .HasForeignKey(x => x.GameId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}