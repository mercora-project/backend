using Mercora.Domain.Entities;
using Mercora.Domain.Enums;

namespace Mercora.Application.Abstractions;

public interface IStoreListingRepository
{
    Task<StoreListing?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<StoreListing?> GetByStoreAndSkuAsync(Guid storeId, string storeSku, CancellationToken cancellationToken);
    Task<ListingPricePeriod?> GetCurrentPricePeriodAsync(Guid storeListingId, CancellationToken cancellationToken);
    Task AddListingAsync(StoreListing listing, CancellationToken cancellationToken);
    Task AddPricePeriodAsync(ListingPricePeriod pricePeriod, CancellationToken cancellationToken);
    Task<IReadOnlyList<ListingPricePeriod>> GetPricePeriodsForCanonicalProductAsync(Guid canonicalProductId, CancellationToken cancellationToken);
    Task<IReadOnlyList<StoreListing>> GetStaleListingsForStoreAsync(Guid storeId, DateTimeOffset staleBeforeUtc, int maxCount, CancellationToken cancellationToken);
    Task<(int PendingCount, int ManualReviewCount)> GetMatchStatusCountsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<StoreListing>> GetListingsByMatchStatusAsync(MatchStatus status, int page, int pageSize, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, (int TotalListings, int StaleListings)>> GetListingHealthByStoreAsync(IReadOnlyDictionary<Guid, DateTimeOffset> staleCutoffsByStore, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
