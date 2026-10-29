using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Application.Services.Adapters;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class AdapterFeatureConfiguration : EntityConfiguration<AdapterFeature>
{
    protected override void ConfigureEntity(EntityTypeBuilder<AdapterFeature> builder)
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

        builder.Property(x => x.Requirements)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.Unit)
            .HasMaxLength(32)
            .IsRequired();

        builder.HasIndex(x => new
        {
            x.GameAdapterId,
            x.Key
        }).IsUnique();

        builder.HasOne(x => x.GameAdapter)
            .WithMany(x => x.Features)
            .HasForeignKey(x => x.GameAdapterId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasData(AdapterCatalog.All.SelectMany(adapter => adapter.Features.Select(feature => new
        {
            feature.Id,
            GameAdapterId = adapter.Id,
            feature.Key,
            feature.Name,
            feature.Description,
            feature.Category,
            feature.Kind,
            feature.DisplayOrder,
            feature.Status,
            feature.Requirements,
            feature.Unit,
            CreatedAt = GameAdapterConfiguration.SeededAt
        })));
    }
}
