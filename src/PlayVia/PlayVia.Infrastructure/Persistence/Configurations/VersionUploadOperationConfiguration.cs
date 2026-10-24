using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class VersionUploadOperationConfiguration
    : EntityConfiguration<VersionUploadOperation>
{
    protected override void ConfigureEntity(
        EntityTypeBuilder<VersionUploadOperation> builder)
    {
        builder.Property(x => x.RequestedVersion)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.StageCode)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.StatusMessage)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.ErrorCode)
            .HasMaxLength(64);

        builder.Property(x => x.ErrorMessage)
            .HasMaxLength(4000);

        builder.HasIndex(x => new
        {
            x.OwnerUserId,
            x.CreatedAt
        });

        builder.HasIndex(x => new
        {
            x.Status,
            x.CreatedAt
        });

        builder.HasOne(x => x.ServerDefinition)
            .WithMany()
            .HasForeignKey(x => x.ServerDefinitionId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(x => x.ServerDefinitionVersion)
            .WithMany()
            .HasForeignKey(x => x.ServerDefinitionVersionId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
