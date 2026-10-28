using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlayVia.Domain.Entities;

namespace PlayVia.Infrastructure.Persistence.Configurations;

public sealed class ServerBackupConfiguration : EntityConfiguration<ServerBackup>
{
    protected override void ConfigureEntity(EntityTypeBuilder<ServerBackup> builder)
    {
        builder.Property(x => x.Reason)
            .HasMaxLength(300)
            .IsRequired();

        builder.HasIndex(x => new
        {
            x.ServerInstanceId,
            x.CreatedAt
        });

        builder.HasOne(x => x.ServerInstance)
            .WithMany(x => x.Backups)
            .HasForeignKey(x => x.ServerInstanceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
