using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class GameConfiguration : EntityConfiguration<Game>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Game> builder)
    {
        builder.Property(x => x.ExternalProvider)
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.ExternalGameId)
            .HasMaxLength(64)
            .IsRequired();

        builder.HasIndex(x => new
        {
            x.ExternalProvider,
            x.ExternalGameId
        }).IsUnique();
    }
}