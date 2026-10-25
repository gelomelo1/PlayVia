using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class HostingProviderConfiguration
    : EntityConfiguration<HostingProvider>
{
    public static readonly Guid AwsId = Guid.Parse("019a1a00-0000-7000-8000-000000000001");
    public static readonly Guid AzureId = Guid.Parse("019a1a00-0000-7000-8000-000000000002");
    public static readonly Guid HetznerId = Guid.Parse("019a1a00-0000-7000-8000-000000000003");

    private static readonly DateTimeOffset SeededAt = new(2026, 10, 25, 0, 0, 0, TimeSpan.Zero);

    protected override void ConfigureEntity(
        EntityTypeBuilder<HostingProvider> builder)
    {
        builder.Property(x => x.Key)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.Name)
            .HasMaxLength(120)
            .IsRequired();

        builder.HasIndex(x => x.Key)
            .IsUnique();

        // Known providers; none has an integration yet, so all are disabled.
        builder.HasData(
            new { Id = AwsId, Key = "aws", Name = "Amazon Web Services", IsEnabled = false, CreatedAt = SeededAt },
            new { Id = AzureId, Key = "azure", Name = "Microsoft Azure", IsEnabled = false, CreatedAt = SeededAt },
            new { Id = HetznerId, Key = "hetzner", Name = "Hetzner", IsEnabled = false, CreatedAt = SeededAt });
    }
}
