using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mercora.Infrastructure.Persistence.Configurations;

public sealed class StoreListingConfiguration : IEntityTypeConfiguration<StoreListing>
{
    public void Configure(EntityTypeBuilder<StoreListing> builder)
    {
        builder.ToTable("store_listings");

        builder.HasKey(l => l.Id);

        builder.Property(l => l.Id)
            .HasColumnName("id");

        builder.Property(l => l.StoreId)
            .HasColumnName("store_id")
            .IsRequired();

        builder.Property(l => l.CanonicalProductId)
            .HasColumnName("canonical_product_id");

        builder.Property(l => l.StoreSku)
            .HasColumnName("store_sku")
            .HasMaxLength(100)
            .UseCollation("C")
            .IsRequired();

        builder.Property(l => l.Url)
            .HasColumnName("url")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(l => l.RawTitle)
            .HasColumnName("raw_title")
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(l => l.RawBrand)
            .HasColumnName("raw_brand")
            .HasMaxLength(150);

        builder.Property(l => l.Currency)
            .HasColumnName("currency")
            .HasMaxLength(3)
            .HasDefaultValue("AED")
            .IsRequired();

        builder.Property(l => l.CurrentPrice)
            .HasColumnName("current_price")
            .HasPrecision(14, 3);

        builder.Property(l => l.OriginalPrice)
            .HasColumnName("original_price")
            .HasPrecision(14, 3);

        builder.Property(l => l.CurrentPriceUsd)
            .HasColumnName("current_price_usd")
            .HasPrecision(14, 3);

        builder.Property(l => l.OriginalPriceUsd)
            .HasColumnName("original_price_usd")
            .HasPrecision(14, 3);

        builder.Ignore(l => l.CurrentPriceAed);
        builder.Ignore(l => l.OriginalPriceAed);

        builder.Property(l => l.InStock)
            .HasColumnName("in_stock")
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(l => l.SellerName)
            .HasColumnName("seller_name")
            .HasMaxLength(255);

        builder.Property(l => l.IsPrimeOrExpress)
            .HasColumnName("is_prime_or_express")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(l => l.MatchStatus)
            .HasColumnName("match_status")
            .HasConversion<string>()
            .HasMaxLength(30)
            .HasDefaultValue(MatchStatus.Pending)
            .IsRequired();

        builder.Property(l => l.MatchConfidence)
            .HasColumnName("match_confidence")
            .HasPrecision(4, 3);

        builder.Property(l => l.MatchAlgorithm)
            .HasColumnName("match_algorithm")
            .HasConversion<string>()
            .HasMaxLength(30);

        builder.Property(l => l.RawAttributesJson)
            .HasColumnName("raw_attributes")
            .HasColumnType("jsonb")
            .HasDefaultValue("{}")
            .IsRequired();

        builder.Property(l => l.LastCrawledAt)
            .HasColumnName("last_crawled_at")
            .IsRequired();

        builder.Property(l => l.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(l => l.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(l => l.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CanonicalProduct>()
            .WithMany()
            .HasForeignKey(l => l.CanonicalProductId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(l => new { l.StoreId, l.StoreSku })
            .IsUnique()
            .HasDatabaseName("uq_store_listing_sku");

        builder.HasIndex(l => l.CanonicalProductId)
            .HasDatabaseName("idx_listings_canonical");

        builder.HasIndex(l => l.MatchStatus)
            .HasDatabaseName("idx_listings_status");

        builder.HasIndex(l => new { l.StoreId, l.LastCrawledAt })
            .HasDatabaseName("idx_listings_store_last_crawled");
    }
}
