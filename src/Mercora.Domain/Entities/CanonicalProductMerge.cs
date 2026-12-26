using Mercora.Domain.Common;

namespace Mercora.Domain.Entities;

public sealed class CanonicalProductMerge : Entity<Guid>
{
    private CanonicalProductMerge()
    {
    }

    private CanonicalProductMerge(
        Guid id,
        Guid sourceCanonicalProductId,
        Guid targetCanonicalProductId,
        string movedListingIdsJson,
        string? reason,
        string mergedBy,
        DateTimeOffset mergedAt)
    {
        Id = id;
        SourceCanonicalProductId = sourceCanonicalProductId;
        TargetCanonicalProductId = targetCanonicalProductId;
        MovedListingIdsJson = movedListingIdsJson;
        Reason = reason;
        MergedBy = mergedBy;
        MergedAt = mergedAt;
    }

    public Guid SourceCanonicalProductId { get; private set; }

    public Guid TargetCanonicalProductId { get; private set; }

    public string MovedListingIdsJson { get; private set; } = "[]";

    public string? Reason { get; private set; }

    public string MergedBy { get; private set; } = null!;

    public DateTimeOffset MergedAt { get; private set; }

    public static Result<CanonicalProductMerge> Create(
        Guid sourceCanonicalProductId,
        Guid targetCanonicalProductId,
        string? movedListingIdsJson,
        string? reason,
        string? mergedBy,
        DateTimeOffset mergedAt)
    {
        if (sourceCanonicalProductId == Guid.Empty)
        {
            return Result.Fail<CanonicalProductMerge>(Error.Invalid("Source canonical product ID is required."));
        }

        if (targetCanonicalProductId == Guid.Empty)
        {
            return Result.Fail<CanonicalProductMerge>(Error.Invalid("Target canonical product ID is required."));
        }

        if (sourceCanonicalProductId == targetCanonicalProductId)
        {
            return Result.Fail<CanonicalProductMerge>(Error.Invalid("Cannot merge a canonical product into itself."));
        }

        if (string.IsNullOrWhiteSpace(mergedBy))
        {
            return Result.Fail<CanonicalProductMerge>(Error.Invalid("MergedBy is required."));
        }

        return Result.Ok(new CanonicalProductMerge(
            Guid.NewGuid(),
            sourceCanonicalProductId,
            targetCanonicalProductId,
            string.IsNullOrWhiteSpace(movedListingIdsJson) ? "[]" : movedListingIdsJson.Trim(),
            string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            mergedBy.Trim(),
            RequireUtc(mergedAt)));
    }

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
