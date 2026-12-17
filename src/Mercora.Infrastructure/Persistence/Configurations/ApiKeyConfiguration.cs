using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mercora.Infrastructure.Persistence.Configurations;

public sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKey>
{
    public void Configure(EntityTypeBuilder<ApiKey> builder)
    {
        builder.ToTable("api_keys");

        builder.HasKey(k => k.Id);

        builder.Property(k => k.Id)
            .HasColumnName("id");

        builder.Property(k => k.OrganizationId)
            .HasColumnName("organization_id")
            .IsRequired();

        builder.Property(k => k.KeyPrefix)
            .HasColumnName("key_prefix")
            .HasMaxLength(12)
            .IsRequired();

        builder.Property(k => k.HashedSecret)
            .HasColumnName("hashed_secret")
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(k => k.Name)
            .HasColumnName("name")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(k => k.IsActive)
            .HasColumnName("is_active")
            .HasDefaultValue(true)
            .IsRequired();

        builder.Property(k => k.LastUsedAt)
            .HasColumnName("last_used_at");

        builder.Property(k => k.ExpiresAt)
            .HasColumnName("expires_at");

        builder.Property(k => k.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(k => k.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();

        builder.HasOne<Organization>()
            .WithMany()
            .HasForeignKey(k => k.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(k => k.HashedSecret)
            .IsUnique()
            .HasDatabaseName("uq_api_key_secret");

        builder.HasIndex(k => k.OrganizationId)
            .HasDatabaseName("ix_api_keys_organization_id");
    }
}
