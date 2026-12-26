using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mercora.Infrastructure.Persistence.Configurations;

public sealed class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        builder.ToTable("stores");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.Id)
            .HasColumnName("id");

        builder.Property(s => s.Name)
            .HasColumnName("name")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(s => s.Domain)
            .HasColumnName("domain")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(s => s.CountryCode)
            .HasColumnName("country_code")
            .HasMaxLength(2)
            .HasDefaultValue("AE")
            .IsRequired();

        builder.Property(s => s.Currency)
            .HasColumnName("currency")
            .HasMaxLength(3)
            .HasDefaultValue("AED")
            .IsRequired();

        builder.Property(s => s.CrawlerKey)
            .HasColumnName("crawler_key")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(s => s.DiscoveryIntervalHours)
            .HasColumnName("discovery_interval_hours")
            .HasDefaultValue(168)
            .IsRequired();

        builder.Property(s => s.RefreshIntervalMinutes)
            .HasColumnName("refresh_interval_minutes")
            .HasDefaultValue(30)
            .IsRequired();

        builder.Property(s => s.LastDiscoveryTriggeredAt)
            .HasColumnName("last_discovery_triggered_at");

        builder.Property(s => s.LastRefreshDispatchedAt)
            .HasColumnName("last_refresh_dispatched_at");

        builder.Property(s => s.IsActive)
            .HasColumnName("is_active")
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(s => s.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(s => s.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();

        builder.HasIndex(s => new { s.Domain, s.CountryCode })
            .IsUnique()
            .HasDatabaseName("uq_stores_domain_country");

        builder.HasIndex(s => s.CrawlerKey)
            .HasDatabaseName("ix_stores_crawler_key");
    }
}
