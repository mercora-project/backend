using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mercora.Infrastructure.Persistence.Configurations;

public sealed class AlertRuleConfiguration : IEntityTypeConfiguration<AlertRule>
{
    public void Configure(EntityTypeBuilder<AlertRule> builder)
    {
        builder.ToTable("alert_rules");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Id)
            .HasColumnName("id");

        builder.Property(r => r.OrganizationId)
            .HasColumnName("organization_id")
            .IsRequired();

        builder.Property(r => r.Name)
            .HasColumnName("name")
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(r => r.RuleType)
            .HasColumnName("rule_type")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(r => r.CanonicalProductId)
            .HasColumnName("canonical_product_id");

        builder.Property(r => r.StoreId)
            .HasColumnName("store_id");

        builder.Property(r => r.CountryCode)
            .HasColumnName("country_code")
            .HasMaxLength(10);

        builder.Property(r => r.Brand)
            .HasColumnName("brand")
            .HasMaxLength(100);

        builder.Property(r => r.ThresholdPrice)
            .HasColumnName("threshold_price")
            .HasPrecision(14, 3);

        builder.Property(r => r.ThresholdCurrency)
            .HasColumnName("threshold_currency")
            .HasMaxLength(3);

        builder.Property(r => r.MinDropPercent)
            .HasColumnName("min_drop_percent")
            .HasPrecision(6, 2);

        builder.Property(r => r.MonitoredSellerName)
            .HasColumnName("monitored_seller_name")
            .HasMaxLength(255);

        builder.Property(r => r.WebhookUrl)
            .HasColumnName("webhook_url")
            .HasMaxLength(2048)
            .IsRequired();

        builder.Property(r => r.WebhookSecret)
            .HasColumnName("webhook_secret")
            .HasMaxLength(128);

        builder.Property(r => r.IsActive)
            .HasColumnName("is_active")
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(r => r.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(r => r.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();

        builder.HasOne<Organization>()
            .WithMany()
            .HasForeignKey(r => r.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<CanonicalProduct>()
            .WithMany()
            .HasForeignKey(r => r.CanonicalProductId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(r => r.StoreId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(r => r.OrganizationId)
            .HasDatabaseName("idx_alert_rules_org");

        builder.HasIndex(r => new { r.IsActive, r.RuleType })
            .HasDatabaseName("idx_alert_rules_active_type");
    }
}
