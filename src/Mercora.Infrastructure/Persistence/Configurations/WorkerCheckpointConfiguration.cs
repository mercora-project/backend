using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mercora.Infrastructure.Persistence.Configurations;

public sealed class WorkerCheckpointConfiguration : IEntityTypeConfiguration<WorkerCheckpoint>
{
    public void Configure(EntityTypeBuilder<WorkerCheckpoint> builder)
    {
        builder.ToTable("worker_checkpoints");

        builder.HasKey(c => c.Key);

        builder.Property(c => c.Key)
            .HasColumnName("key")
            .HasMaxLength(100)
            .UseCollation("C")
            .IsRequired();

        builder.Property(c => c.LastProcessedId)
            .HasColumnName("last_processed_id")
            .IsRequired();

        builder.Property(c => c.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();
    }
}
