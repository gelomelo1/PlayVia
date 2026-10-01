using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class SecretConfiguration : EntityConfiguration<Secret>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Secret> builder)
    {
        builder.Property(x => x.Name)
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(x => x.EncryptedPayload)
            .HasColumnType("bytea")
            .IsRequired();

        builder.Property(x => x.EncryptionKeyId)
            .HasMaxLength(128)
            .IsRequired();

        builder.HasIndex(x => new
        {
            x.OwnerUserId,
            x.Name
        }).IsUnique();
    }
}