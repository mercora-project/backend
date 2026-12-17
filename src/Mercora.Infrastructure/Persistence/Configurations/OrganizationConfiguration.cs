using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mercora.Infrastructure.Persistence.Configurations;

public sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder.ToTable("organizations");

        builder.HasKey(o => o.Id);

        builder.Property(o => o.Id)
            .HasColumnName("id");

        builder.Property(o => o.Name)
            .HasColumnName("name")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(o => o.BillingEmail)
            .HasColumnName("billing_email")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(o => o.CreditBalance)
            .HasColumnName("credit_balance")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(o => o.Tier)
            .HasColumnName("tier")
            .HasConversion<string>()
            .HasMaxLength(30)
            .HasDefaultValue(SubscriptionTier.Starter10K)
            .HasSentinel((SubscriptionTier)0)
            .IsRequired();

        builder.Property(o => o.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(o => o.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();

        builder.HasIndex(o => o.BillingEmail)
            .HasDatabaseName("ix_organizations_billing_email");
    }
}
