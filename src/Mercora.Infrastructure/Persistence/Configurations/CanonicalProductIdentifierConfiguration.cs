using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mercora.Infrastructure.Persistence.Configurations;

public sealed class CanonicalProductIdentifierConfiguration : IEntityTypeConfiguration<CanonicalProductIdentifier>
{
    public void Configure(EntityTypeBuilder<CanonicalProductIdentifier> builder)
    {
        builder.ToTable("canonical_product_identifiers");

        builder.HasKey(i => i.Id);

        builder.Property(i => i.Id)
            .HasColumnName("id");

        builder.Property(i => i.CanonicalProductId)
            .HasColumnName("canonical_product_id")
            .IsRequired();

        builder.Property(i => i.IdentifierType)
            .HasColumnName("identifier_type")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(i => i.Value)
            .HasColumnName("value")
            .HasMaxLength(128)
            .UseCollation("C")
            .IsRequired();

        builder.Property(i => i.NormalizedValue)
            .HasColumnName("normalized_value")
            .HasMaxLength(128)
            .UseCollation("C")
            .IsRequired();

        builder.Property(i => i.NormalizedBrand)
            .HasColumnName("normalized_brand")
            .HasMaxLength(100);

        builder.Property(i => i.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.HasOne<CanonicalProduct>()
            .WithMany()
            .HasForeignKey(i => i.CanonicalProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(i => new { i.IdentifierType, i.NormalizedValue })
            .IsUnique()
            .HasFilter("identifier_type = 'Gtin'")
            .HasDatabaseName("uq_canonical_identifier_gtin");

        builder.HasIndex(i => new { i.IdentifierType, i.NormalizedBrand, i.NormalizedValue })
            .HasDatabaseName("idx_canonical_identifier_lookup");

        builder.HasIndex(i => i.CanonicalProductId)
            .HasDatabaseName("idx_canonical_identifier_product");
    }
}
