using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mercora.Infrastructure.Persistence.Configurations;

public sealed class CanonicalProductMergeConfiguration : IEntityTypeConfiguration<CanonicalProductMerge>
{
    public void Configure(EntityTypeBuilder<CanonicalProductMerge> builder)
    {
        builder.ToTable("canonical_product_merges");

        builder.HasKey(m => m.Id);

        builder.Property(m => m.Id)
            .HasColumnName("id");

        builder.Property(m => m.SourceCanonicalProductId)
            .HasColumnName("source_canonical_product_id")
            .IsRequired();

        builder.Property(m => m.TargetCanonicalProductId)
            .HasColumnName("target_canonical_product_id")
            .IsRequired();

        builder.Property(m => m.MovedListingIdsJson)
            .HasColumnName("moved_listing_ids")
            .HasColumnType("jsonb")
            .HasDefaultValue("[]")
            .IsRequired();

        builder.Property(m => m.Reason)
            .HasColumnName("reason")
            .HasMaxLength(500);

        builder.Property(m => m.MergedBy)
            .HasColumnName("merged_by")
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(m => m.MergedAt)
            .HasColumnName("merged_at")
            .IsRequired();

        builder.HasOne<CanonicalProduct>()
            .WithMany()
            .HasForeignKey(m => m.SourceCanonicalProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CanonicalProduct>()
            .WithMany()
            .HasForeignKey(m => m.TargetCanonicalProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(m => m.SourceCanonicalProductId)
            .HasDatabaseName("idx_canonical_merge_source");

        builder.HasIndex(m => m.TargetCanonicalProductId)
            .HasDatabaseName("idx_canonical_merge_target");
    }
}
