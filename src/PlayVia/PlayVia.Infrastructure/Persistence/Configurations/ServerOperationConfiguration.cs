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

        builder.Property(x => x.StageCode)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.StatusMessage)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.IssuesJson)
            .HasDefaultValueSql("'[]'::jsonb")
            .IsRequired();

        builder.Ignore(x => x.IsActive);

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

        // Serializes lifecycle work: at most one Pending or Running operation
        // per instance, even when requests race.
        builder.HasIndex(x => x.ServerInstanceId)
            .IsUnique()
            .HasFilter("\"Status\" IN ('Pending', 'Running')")
            .HasDatabaseName("IX_ServerOperations_ServerInstanceId_Active");

        // A create request has no instance yet, so its key is scoped to the user.
        builder.HasIndex(x => new
        {
            x.RequestedByUserId,
            x.IdempotencyKey
        })
            .IsUnique()
            .HasFilter("\"IdempotencyKey\" IS NOT NULL AND \"Type\" = 'Create'")
            .HasDatabaseName("IX_ServerOperations_RequestedByUserId_CreateIdempotencyKey");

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