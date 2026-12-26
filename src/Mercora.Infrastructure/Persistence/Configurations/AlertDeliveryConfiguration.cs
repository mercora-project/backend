using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mercora.Infrastructure.Persistence.Configurations;

public sealed class AlertDeliveryConfiguration : IEntityTypeConfiguration<AlertDelivery>
{
    public void Configure(EntityTypeBuilder<AlertDelivery> builder)
    {
        builder.ToTable("alert_deliveries");

        builder.HasKey(d => d.Id);

        builder.Property(d => d.Id)
            .HasColumnName("id");

        builder.Property(d => d.AlertRuleId)
            .HasColumnName("alert_rule_id")
            .IsRequired();

        builder.Property(d => d.OrganizationId)
            .HasColumnName("organization_id")
            .IsRequired();

        builder.Property(d => d.ListingPricePeriodId)
            .HasColumnName("listing_price_period_id")
            .IsRequired();

        builder.Property(d => d.StoreListingId)
            .HasColumnName("store_listing_id")
            .IsRequired();

        builder.Property(d => d.CanonicalProductId)
            .HasColumnName("canonical_product_id");

        builder.Property(d => d.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(AlertDeliveryStatus.Pending)
            .HasSentinel((AlertDeliveryStatus)0)
            .IsRequired();

        builder.Property(d => d.PayloadJson)
            .HasColumnName("payload_json")
            .HasColumnType("jsonb")
            .HasDefaultValue("{}")
            .IsRequired();

        builder.Property(d => d.AttemptCount)
            .HasColumnName("attempt_count")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(d => d.NextAttemptAt)
            .HasColumnName("next_attempt_at")
            .IsRequired();

        builder.Property(d => d.DeliveredAt)
            .HasColumnName("delivered_at");

        builder.Property(d => d.LastHttpStatusCode)
            .HasColumnName("last_http_status_code");

        builder.Property(d => d.LastError)
            .HasColumnName("last_error")
            .HasMaxLength(1000);

        builder.Property(d => d.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(d => d.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();

        builder.HasOne<AlertRule>()
            .WithMany()
            .HasForeignKey(d => d.AlertRuleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Organization>()
            .WithMany()
            .HasForeignKey(d => d.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ListingPricePeriod>()
            .WithMany()
            .HasForeignKey(d => d.ListingPricePeriodId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(d => new { d.AlertRuleId, d.ListingPricePeriodId })
            .IsUnique()
            .HasDatabaseName("uq_alert_delivery_rule_period");

        builder.HasIndex(d => new { d.Status, d.NextAttemptAt })
            .HasDatabaseName("idx_alert_delivery_pending");

        builder.HasIndex(d => new { d.OrganizationId, d.CreatedAt })
            .HasDatabaseName("idx_alert_delivery_org_created");
    }
}
