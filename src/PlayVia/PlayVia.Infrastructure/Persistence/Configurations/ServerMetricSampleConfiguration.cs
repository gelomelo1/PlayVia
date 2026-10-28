using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

// Time-series rows: no audit columns or row version (not an Entity).
public sealed class ServerMetricSampleConfiguration : IEntityTypeConfiguration<ServerMetricSample>
{
    public void Configure(EntityTypeBuilder<ServerMetricSample> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .UseIdentityAlwaysColumn();

        builder.Property(x => x.Metric)
            .HasMaxLength(64)
            .IsRequired();

        builder.HasIndex(x => new
        {
            x.ServerInstanceId,
            x.Metric,
            x.ObservedAt
        });

        builder.HasIndex(x => x.ObservedAt);

        builder.HasOne(x => x.ServerInstance)
            .WithMany(x => x.MetricSamples)
            .HasForeignKey(x => x.ServerInstanceId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
