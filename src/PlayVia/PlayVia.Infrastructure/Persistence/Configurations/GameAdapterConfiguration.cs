using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Application.Services.Adapters;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class GameAdapterConfiguration : EntityConfiguration<GameAdapter>
{
    internal static readonly DateTimeOffset SeededAt = new(2026, 10, 28, 0, 0, 0, TimeSpan.Zero);

    protected override void ConfigureEntity(EntityTypeBuilder<GameAdapter> builder)
    {
        builder.Property(x => x.Key)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.Name)
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.Applicability)
            .HasMaxLength(500)
            .IsRequired();

        // Structural comparison keeps the seeded list from looking changed on
        // every model build (lists otherwise compare by reference).
        builder.Property(x => x.SupportedGames)
            .HasColumnType("text[]")
            .HasDefaultValueSql("ARRAY[]::text[]")
            .IsRequired()
            .Metadata.SetValueComparer(new ValueComparer<List<string>>(
                (left, right) => left!.SequenceEqual(right!),
                value => value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode(StringComparison.Ordinal))),
                value => value.ToList()));

        builder.HasIndex(x => x.Key)
            .IsUnique();

        // Registry rows come from AdapterCatalog; implementations are matched by key.
        builder.HasData(AdapterCatalog.All.Select(adapter => new
        {
            adapter.Id,
            adapter.Key,
            adapter.Name,
            adapter.Description,
            adapter.Status,
            adapter.Applicability,
            SupportedGames = adapter.SupportedGames.ToList(),
            CreatedAt = SeededAt
        }));
    }
}
