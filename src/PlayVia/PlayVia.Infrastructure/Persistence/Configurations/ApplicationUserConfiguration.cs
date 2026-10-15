using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class ApplicationUserConfiguration
    : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.DisplayName)
            .HasMaxLength(160)
            .IsRequired();

        builder.Property(x => x.NormalizedDisplayName)
            .HasMaxLength(160)
            .IsRequired();

        builder.HasIndex(x => x.NormalizedDisplayName)
            .IsUnique()
            .HasDatabaseName("DisplayNameIndex");

        builder.HasIndex(x => x.CompletedRegistrationId)
            .IsUnique()
            .HasDatabaseName("CompletedRegistrationIdIndex");

        builder.Property(x => x.CreatedAt)
            .HasDefaultValueSql("now()");
    }
}
