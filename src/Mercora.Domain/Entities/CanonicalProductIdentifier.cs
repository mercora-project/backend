using Mercora.Domain.Common;
using Mercora.Domain.Enums;

namespace Mercora.Domain.Entities;

public sealed class CanonicalProductIdentifier : Entity<Guid>
{
    private CanonicalProductIdentifier()
    {
    }

    private CanonicalProductIdentifier(
        Guid id,
        Guid canonicalProductId,
        ProductIdentifierType identifierType,
        string value,
        string normalizedValue,
        string? normalizedBrand,
        DateTimeOffset createdAt)
    {
        Id = id;
        CanonicalProductId = canonicalProductId;
        IdentifierType = identifierType;
        Value = value;
        NormalizedValue = normalizedValue;
        NormalizedBrand = normalizedBrand;
        CreatedAt = createdAt;
    }

    public Guid CanonicalProductId { get; private set; }

    public ProductIdentifierType IdentifierType { get; private set; }

    public string Value { get; private set; } = null!;

    public string NormalizedValue { get; private set; } = null!;

    public string? NormalizedBrand { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Result<CanonicalProductIdentifier> Create(
        Guid canonicalProductId,
        ProductIdentifierType identifierType,
        string? value,
        string? brand,
        DateTimeOffset createdAt)
    {
        if (canonicalProductId == Guid.Empty)
        {
            return Result.Fail<CanonicalProductIdentifier>(Error.Invalid("Canonical product ID is required."));
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            return Result.Fail<CanonicalProductIdentifier>(Error.Invalid("Identifier value is required."));
        }

        var trimmedValue = value.Trim();
        var normalizedValue = NormalizeValue(trimmedValue);
        if (string.IsNullOrWhiteSpace(normalizedValue))
        {
            return Result.Fail<CanonicalProductIdentifier>(Error.Invalid("Identifier normalized value is empty."));
        }

        var normalizedBrand = string.IsNullOrWhiteSpace(brand) ? null : brand.Trim().ToLowerInvariant();

        return Result.Ok(new CanonicalProductIdentifier(
            Guid.NewGuid(),
            canonicalProductId,
            identifierType,
            trimmedValue,
            normalizedValue,
            normalizedBrand,
            RequireUtc(createdAt)));
    }

    public void ReassignTo(Guid newCanonicalProductId)
    {
        if (newCanonicalProductId == Guid.Empty)
        {
            throw new ArgumentException("Canonical product ID cannot be empty.", nameof(newCanonicalProductId));
        }

        CanonicalProductId = newCanonicalProductId;
    }

    public static string NormalizeValue(string value)
    {
        var chars = value
            .Where(c => !char.IsWhiteSpace(c) && c != '-')
            .ToArray();

        return new string(chars).ToUpperInvariant();
    }

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
