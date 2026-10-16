using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class ServerOperationConfiguration
    : EntityConfiguration<ServerOperation>
{
    protected override void ConfigureEntity(
        EntityTypeBuilder<ServerOperation> builder)
    {
        builder.Property(x => x.IdempotencyKey)
            .HasMaxLength(128);

        builder.Property(x => x.ErrorCode)
            .HasMaxLength(64);

        builder.Property(x => x.ErrorMessage)
            .HasMaxLength(4000);

        builder.HasIndex(x => new
        {
            x.Status,
            x.CreatedAt
        });

        builder.HasIndex(x => new
        {
            x.ServerInstanceId,
            x.CreatedAt
        });

        builder.HasIndex(x => new
        {
            x.ServerInstanceId,
            x.IdempotencyKey
        })
            .IsUnique()
            .HasFilter("\"IdempotencyKey\" IS NOT NULL");

        builder.HasOne(x => x.ServerInstance)
            .WithMany(x => x.Operations)
            .HasForeignKey(x => x.ServerInstanceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.RequestedByUser)
            .WithMany(x => x.RequestedOperations)
            .HasForeignKey(x => x.RequestedByUserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}