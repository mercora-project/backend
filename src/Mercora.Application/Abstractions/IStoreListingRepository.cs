using Mercora.Domain.Entities;

namespace Mercora.Application.Abstractions;

public interface IStoreListingRepository
{
    Task<StoreListing?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<StoreListing?> GetByStoreAndSkuAsync(Guid storeId, string storeSku, CancellationToken cancellationToken);
    Task<ListingPricePeriod?> GetCurrentPricePeriodAsync(Guid storeListingId, CancellationToken cancellationToken);
    Task AddListingAsync(StoreListing listing, CancellationToken cancellationToken);
    Task AddPricePeriodAsync(ListingPricePeriod pricePeriod, CancellationToken cancellationToken);
    Task<IReadOnlyList<ListingPricePeriod>> GetPricePeriodsForCanonicalProductAsync(Guid canonicalProductId, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
