using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;
using PlayVia.Domain.Interfaces;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public abstract class EntityConfiguration<TEntity>
    : IEntityTypeConfiguration<TEntity>
    where TEntity : Entity
{
    public void Configure(EntityTypeBuilder<TEntity> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedOnAdd();

        builder.Property(x => x.CreatedAt)
            .HasDefaultValueSql("now()");

        builder.HasOne(x => x.CreatedByUser)
            .WithMany($"Created{GetPluralEntityName()}")
            .HasForeignKey(x => x.CreatedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(x => x.ModifiedByUser)
            .WithMany($"Modified{GetPluralEntityName()}")
            .HasForeignKey(x => x.UpdatedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        if (typeof(IOwnedEntity).IsAssignableFrom(typeof(TEntity)))
        {
            builder.HasOne<ApplicationUser>("OwnerUser")
                .WithMany($"Owned{GetPluralEntityName()}")
                .HasForeignKey(nameof(IOwnedEntity.OwnerUserId))
                .OnDelete(DeleteBehavior.Restrict);
        }

        foreach (var property in builder.Metadata.GetProperties().ToArray())
        {
            if (property.ClrType.IsEnum)
            {
                builder.Property(property.Name)
                    .HasConversion(typeof(string))
                    .HasMaxLength(32);
            }

            if (property.ClrType == typeof(string)
                && property.Name.EndsWith("Json", StringComparison.Ordinal))
            {
                builder.Property(property.Name)
                    .HasColumnType("jsonb");
            }
        }

        ConfigureEntity(builder);
    }

    protected abstract void ConfigureEntity(
        EntityTypeBuilder<TEntity> builder);

    private static string GetPluralEntityName() =>
        typeof(TEntity) == typeof(Game)
            ? "Games"
            : $"{typeof(TEntity).Name}s";
}