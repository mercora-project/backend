using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;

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

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }
}
