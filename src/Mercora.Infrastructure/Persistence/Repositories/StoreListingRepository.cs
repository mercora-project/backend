using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Persistence.Repositories;

public sealed class StoreListingRepository(AppDbContext dbContext) : IStoreListingRepository
{
    public Task<StoreListing?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.StoreListings.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public Task<StoreListing?> GetByStoreAndSkuAsync(Guid storeId, string storeSku, CancellationToken cancellationToken)
        => dbContext.StoreListings.FirstOrDefaultAsync(
            l => l.StoreId == storeId && l.StoreSku == storeSku,
            cancellationToken);

    public Task<ListingPricePeriod?> GetCurrentPricePeriodAsync(Guid storeListingId, CancellationToken cancellationToken)
        => dbContext.ListingPricePeriods.FirstOrDefaultAsync(
            p => p.StoreListingId == storeListingId && p.IsCurrent,
            cancellationToken);

    public async Task AddListingAsync(StoreListing listing, CancellationToken cancellationToken)
        => await dbContext.StoreListings.AddAsync(listing, cancellationToken);

    public async Task AddPricePeriodAsync(ListingPricePeriod pricePeriod, CancellationToken cancellationToken)
        => await dbContext.ListingPricePeriods.AddAsync(pricePeriod, cancellationToken);

    public async Task<IReadOnlyList<ListingPricePeriod>> GetPricePeriodsForCanonicalProductAsync(Guid canonicalProductId, CancellationToken cancellationToken)
        => await dbContext.ListingPricePeriods
            .AsNoTracking()
            .Join(
                dbContext.StoreListings.Where(l => l.CanonicalProductId == canonicalProductId),
                period => period.StoreListingId,
                listing => listing.Id,
                (period, listing) => period)
            .OrderBy(p => p.StartedAt)
            .ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}
