using Mercora.Domain.Common;

namespace Mercora.Domain.Entities;

public sealed class ListingMatchExclusion
{
    private ListingMatchExclusion()
    {
    }

    private ListingMatchExclusion(
        Guid storeListingId,
        Guid canonicalProductId,
        string? reason,
        DateTimeOffset createdAt)
    {
        StoreListingId = storeListingId;
        CanonicalProductId = canonicalProductId;
        Reason = reason;
        CreatedAt = createdAt;
    }

    public Guid StoreListingId { get; private set; }

    public Guid CanonicalProductId { get; private set; }

    public string? Reason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Result<ListingMatchExclusion> Create(
        Guid storeListingId,
        Guid canonicalProductId,
        string? reason,
        DateTimeOffset createdAt)
    {
        if (storeListingId == Guid.Empty)
        {
            return Result.Fail<ListingMatchExclusion>(Error.Invalid("Store listing ID is required."));
        }

        if (canonicalProductId == Guid.Empty)
        {
            return Result.Fail<ListingMatchExclusion>(Error.Invalid("Canonical product ID is required."));
        }

        return Result.Ok(new ListingMatchExclusion(
            storeListingId,
            canonicalProductId,
            string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            RequireUtc(createdAt)));
    }

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
