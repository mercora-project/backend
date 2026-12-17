using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mercora.Infrastructure.Persistence.Configurations;

public sealed class ListingPricePeriodConfiguration : IEntityTypeConfiguration<ListingPricePeriod>
{
    public void Configure(EntityTypeBuilder<ListingPricePeriod> builder)
    {
        builder.ToTable("listing_price_periods");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Id)
            .HasColumnName("id")
            .UseIdentityAlwaysColumn();

        builder.Property(p => p.StoreListingId)
            .HasColumnName("store_listing_id")
            .IsRequired();

        builder.Property(p => p.Currency)
            .HasColumnName("currency")
            .HasMaxLength(3)
            .HasDefaultValue("AED")
            .IsRequired();

        builder.Property(p => p.Price)
            .HasColumnName("price")
            .HasPrecision(12, 2)
            .IsRequired();

        builder.Property(p => p.OriginalPrice)
            .HasColumnName("original_price")
            .HasPrecision(12, 2);

        builder.Property(p => p.PriceUsd)
            .HasColumnName("price_usd")
            .HasPrecision(12, 2);

        builder.Property(p => p.OriginalPriceUsd)
            .HasColumnName("original_price_usd")
            .HasPrecision(12, 2);

        builder.Property(p => p.FxRateUsed)
            .HasColumnName("fx_rate_used")
            .HasPrecision(12, 6);

        builder.Ignore(p => p.PriceAed);
        builder.Ignore(p => p.OriginalPriceAed);
        builder.Ignore(p => p.PreviousPriceAed);

        builder.Property(p => p.DiscountPercent)
            .HasColumnName("discount_percent")
            .HasPrecision(5, 2);

        builder.Property(p => p.InStock)
            .HasColumnName("in_stock")
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(p => p.SellerName)
            .HasColumnName("seller_name")
            .HasMaxLength(255);

        builder.Property(p => p.StartedAt)
            .HasColumnName("started_at")
            .IsRequired();

        builder.Property(p => p.LastConfirmedAt)
            .HasColumnName("last_confirmed_at")
            .IsRequired();

        builder.Property(p => p.EndedAt)
            .HasColumnName("ended_at");

        builder.Property(p => p.PreviousPrice)
            .HasColumnName("previous_price")
            .HasPrecision(12, 2);

        builder.Property(p => p.PreviousPriceUsd)
            .HasColumnName("previous_price_usd")
            .HasPrecision(12, 2);

        builder.Property(p => p.PriceChangePercent)
            .HasColumnName("price_change_percent")
            .HasPrecision(5, 2);

        builder.Property(p => p.IsCurrent)
            .HasColumnName("is_current")
            .HasDefaultValue(true)
            .IsRequired();

        builder.HasOne<StoreListing>()
            .WithMany()
            .HasForeignKey(p => p.StoreListingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(p => new { p.StoreListingId, p.IsCurrent })
            .HasDatabaseName("idx_price_period_current");

        builder.HasIndex(p => new { p.StoreListingId, p.StartedAt })
            .HasDatabaseName("idx_price_period_timeline");
    }
}
