using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mercora.Infrastructure.Persistence.Configurations;

public sealed class ListingMatchExclusionConfiguration : IEntityTypeConfiguration<ListingMatchExclusion>
{
    public void Configure(EntityTypeBuilder<ListingMatchExclusion> builder)
    {
        builder.ToTable("listing_match_exclusions");

        builder.HasKey(e => new { e.StoreListingId, e.CanonicalProductId });

        builder.Property(e => e.StoreListingId)
            .HasColumnName("store_listing_id")
            .IsRequired();

        builder.Property(e => e.CanonicalProductId)
            .HasColumnName("canonical_product_id")
            .IsRequired();

        builder.Property(e => e.Reason)
            .HasColumnName("reason")
            .HasMaxLength(500);

        builder.Property(e => e.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.HasOne<StoreListing>()
            .WithMany()
            .HasForeignKey(e => e.StoreListingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<CanonicalProduct>()
            .WithMany()
            .HasForeignKey(e => e.CanonicalProductId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
