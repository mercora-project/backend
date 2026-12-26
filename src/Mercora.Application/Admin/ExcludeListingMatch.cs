using Mercora.Application.Abstractions;
using Mercora.Domain.Common;

namespace Mercora.Application.Admin;

public sealed record ExcludeListingMatchCommand(
    Guid StoreListingId,
    Guid CanonicalProductId,
    string? Reason);

public sealed record ExcludeListingMatchResponse(
    Guid StoreListingId,
    Guid CanonicalProductId,
    bool UnmatchedFromExcluded,
    string MatchStatus);

public sealed class ExcludeListingMatchHandler(
    IStoreListingRepository storeListings,
    ICanonicalProductMergeService mergeService,
    IProductIndexService productIndexService,
    TimeProvider timeProvider)
{
    public async Task<Result<ExcludeListingMatchResponse>> HandleAsync(
        ExcludeListingMatchCommand command,
        CancellationToken cancellationToken)
    {
        if (command.StoreListingId == Guid.Empty || command.CanonicalProductId == Guid.Empty)
        {
            return Result.Fail<ExcludeListingMatchResponse>(Error.Invalid("Store listing ID and canonical product ID are required."));
        }

        var listing = await storeListings.GetByIdAsync(command.StoreListingId, cancellationToken);
        if (listing is null)
        {
            return Result.Fail<ExcludeListingMatchResponse>(Error.NotFound("Store listing not found."));
        }

        var now = timeProvider.GetUtcNow().ToUniversalTime();
        await mergeService.AddExclusionIfMissingAsync(
            command.StoreListingId,
            command.CanonicalProductId,
            command.Reason,
            now,
            cancellationToken);

        var unmatched = false;
        if (listing.CanonicalProductId == command.CanonicalProductId)
        {
            listing.Unmatch(now);
            await storeListings.SaveChangesAsync(cancellationToken);
            unmatched = true;

            try
            {
                await productIndexService.SyncProductsByIdsAsync([command.CanonicalProductId], cancellationToken);
            }
            catch
            {
            }
        }

        return Result.Ok(new ExcludeListingMatchResponse(
            listing.Id,
            command.CanonicalProductId,
            unmatched,
            listing.MatchStatus.ToString()));
    }
}
