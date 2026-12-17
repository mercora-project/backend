using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mercora.Infrastructure.Persistence.Configurations;

public sealed class CanonicalProductConfiguration : IEntityTypeConfiguration<CanonicalProduct>
{
    public void Configure(EntityTypeBuilder<CanonicalProduct> builder)
    {
        builder.ToTable("canonical_products");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Id)
            .HasColumnName("id");

        builder.Property(p => p.MasterSku)
            .HasColumnName("master_sku")
            .HasMaxLength(64)
            .UseCollation("C")
            .IsRequired();

        builder.Property(p => p.Title)
            .HasColumnName("title")
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(p => p.Brand)
            .HasColumnName("brand")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(p => p.Model)
            .HasColumnName("model")
            .HasMaxLength(100);

        builder.Property(p => p.EanOrUpc)
            .HasColumnName("ean_or_upc")
            .HasMaxLength(32)
            .UseCollation("C");

        builder.Property(p => p.Mpn)
            .HasColumnName("mpn")
            .HasMaxLength(64);

        builder.Property(p => p.CategoryPath)
            .HasColumnName("category_path")
            .HasMaxLength(255);

        builder.Property(p => p.NormalizedSpecsJson)
            .HasColumnName("normalized_specs")
            .HasColumnType("jsonb")
            .HasDefaultValue("{}")
            .IsRequired();

        builder.Property(p => p.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(p => p.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();

        builder.HasIndex(p => p.MasterSku)
            .IsUnique()
            .HasDatabaseName("ix_canonical_products_master_sku");

        builder.HasIndex(p => p.EanOrUpc)
            .HasDatabaseName("idx_canonical_ean");

        builder.HasIndex(p => new { p.Brand, p.Model })
            .HasDatabaseName("idx_canonical_brand_model");

        builder.HasIndex(p => p.NormalizedSpecsJson)
            .HasMethod("gin")
            .HasDatabaseName("idx_canonical_normalized_specs");
    }
}
