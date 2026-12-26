using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;

namespace Mercora.Integration.Tests.Fakes;

public sealed class FakeStoreListingRepository : IStoreListingRepository
{
    public List<StoreListing> Listings { get; } = [];
    public List<ListingPricePeriod> PricePeriods { get; } = [];
    public int SaveChangesCallCount { get; private set; }

    public Task<StoreListing?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => Task.FromResult(Listings.FirstOrDefault(l => l.Id == id));

    public Task<StoreListing?> GetByStoreAndSkuAsync(Guid storeId, string storeSku, CancellationToken cancellationToken)
        => Task.FromResult(Listings.FirstOrDefault(l => l.StoreId == storeId && l.StoreSku == storeSku));

    public Task<ListingPricePeriod?> GetCurrentPricePeriodAsync(Guid storeListingId, CancellationToken cancellationToken)
        => Task.FromResult(PricePeriods.FirstOrDefault(p => p.StoreListingId == storeListingId && p.IsCurrent));

    public Task AddListingAsync(StoreListing listing, CancellationToken cancellationToken)
    {
        Listings.Add(listing);
        return Task.CompletedTask;
    }

    public Task AddPricePeriodAsync(ListingPricePeriod pricePeriod, CancellationToken cancellationToken)
    {
        PricePeriods.Add(pricePeriod);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ListingPricePeriod>> GetPricePeriodsForCanonicalProductAsync(Guid canonicalProductId, CancellationToken cancellationToken)
    {
        var matchingListingIds = Listings.Where(l => l.CanonicalProductId == canonicalProductId).Select(l => l.Id).ToHashSet();
        var periods = PricePeriods.Where(p => matchingListingIds.Contains(p.StoreListingId)).OrderBy(p => p.StartedAt).ToList();
        return Task.FromResult<IReadOnlyList<ListingPricePeriod>>(periods);
    }

    public Task<IReadOnlyList<StoreListing>> GetStaleListingsForStoreAsync(
        Guid storeId,
        DateTimeOffset staleBeforeUtc,
        int maxCount,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<StoreListing> result = Listings
            .Where(l => l.StoreId == storeId && l.LastCrawledAt <= staleBeforeUtc)
            .OrderBy(l => l.LastCrawledAt)
            .Take(maxCount)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<(int PendingCount, int ManualReviewCount)> GetMatchStatusCountsAsync(CancellationToken cancellationToken)
    {
        var pending = Listings.Count(l => l.MatchStatus == MatchStatus.Pending);
        var review = Listings.Count(l => l.MatchStatus == MatchStatus.ManualReview);
        return Task.FromResult((pending, review));
    }

    public Task<IReadOnlyList<StoreListing>> GetListingsByMatchStatusAsync(
        MatchStatus status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var safePage = page < 1 ? 1 : page;
        var safeSize = pageSize is < 1 or > 100 ? 20 : pageSize;
        IReadOnlyList<StoreListing> result = Listings
            .Where(l => l.MatchStatus == status)
            .OrderByDescending(l => l.LastCrawledAt)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<IReadOnlyDictionary<Guid, (int TotalListings, int StaleListings)>> GetListingHealthByStoreAsync(
        IReadOnlyDictionary<Guid, DateTimeOffset> staleCutoffsByStore,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, (int TotalListings, int StaleListings)>();
        foreach (var group in Listings.GroupBy(l => l.StoreId))
        {
            var stale = staleCutoffsByStore.TryGetValue(group.Key, out var cutoff)
                ? group.Count(l => l.LastCrawledAt <= cutoff)
                : 0;
            result[group.Key] = (group.Count(), stale);
        }

        return Task.FromResult<IReadOnlyDictionary<Guid, (int TotalListings, int StaleListings)>>(result);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }
}
