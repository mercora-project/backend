using Mercora.Application.Abstractions;
using Mercora.Domain.Common;

namespace Mercora.Application.Catalog.GetProductPriceHistory;

public sealed class GetProductPriceHistoryHandler(
    ICanonicalProductRepository canonicalProducts,
    IStoreListingRepository storeListingRepository,
    IStoreRepository storeRepository,
    ICacheService cacheService)
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    public async Task<Result<GetProductPriceHistoryResponse>> HandleAsync(
        GetProductPriceHistoryQuery query,
        CancellationToken cancellationToken)
    {
        if (query.CanonicalProductId == Guid.Empty)
        {
            return Result.Fail<GetProductPriceHistoryResponse>(Error.Invalid("Canonical product ID is required."));
        }

        var targetCurrency = string.IsNullOrWhiteSpace(query.Currency) ? "AED" : query.Currency.Trim().ToUpperInvariant();
        var cacheKey = $"product_price_history:{query.CanonicalProductId}:{targetCurrency}";
        var cached = await cacheService.GetAsync<GetProductPriceHistoryResponse>(cacheKey, cancellationToken);
        if (cached is not null)
        {
            return Result.Ok(cached);
        }

        var product = await canonicalProducts.GetByIdAsync(query.CanonicalProductId, cancellationToken);
        if (product is null)
        {
            return Result.Fail<GetProductPriceHistoryResponse>(Error.NotFound("Canonical product not found."));
        }

        var listings = await canonicalProducts.GetListingsForCanonicalProductAsync(query.CanonicalProductId, cancellationToken);
        var listingsById = listings.ToDictionary(l => l.Id);
        var periods = await storeListingRepository.GetPricePeriodsForCanonicalProductAsync(query.CanonicalProductId, cancellationToken);
        var stores = (await storeRepository.GetAllAsync(cancellationToken)).ToDictionary(s => s.Id);

        var timeline = new List<PricePointDto>();

        foreach (var period in periods)
        {
            if (!listingsById.TryGetValue(period.StoreListingId, out var listing))
            {
                continue;
            }

            stores.TryGetValue(listing.StoreId, out var store);
            var storeName = store?.Name ?? "Partner Store";
            var storeDomain = store?.Domain ?? string.Empty;

            var convertedPrice = ExchangeRateHelper.Convert(period.Price, period.Currency, targetCurrency);
            var convertedOriginal = period.OriginalPrice.HasValue
                ? ExchangeRateHelper.Convert(period.OriginalPrice.Value, period.Currency, targetCurrency)
                : (decimal?)null;
            var convertedPrevious = period.PreviousPrice.HasValue
                ? ExchangeRateHelper.Convert(period.PreviousPrice.Value, period.Currency, targetCurrency)
                : (decimal?)null;

            timeline.Add(new PricePointDto(
                period.StartedAt,
                listing.StoreId,
                storeName,
                storeDomain,
                listing.StoreSku,
                convertedPrice,
                convertedOriginal,
                convertedPrevious,
                period.PriceChangePercent,
                period.InStock,
                period.IsCurrent));
        }

        var storeSummaries = new List<StorePriceSummaryDto>();
        var distinctStoreIds = listings.Select(l => l.StoreId).Distinct().ToList();

        foreach (var storeId in distinctStoreIds)
        {
            stores.TryGetValue(storeId, out var store);
            var storeName = store?.Name ?? "Partner Store";
            var storeDomain = store?.Domain ?? string.Empty;

            var storePoints = timeline.Where(p => p.StoreId == storeId).ToList();
            if (storePoints.Count > 0)
            {
                var currentPoint = storePoints.LastOrDefault(p => p.IsCurrent) ?? storePoints.Last();
                var lowest = storePoints.Min(p => p.Price);
                var highest = storePoints.Max(p => p.Price);

                storeSummaries.Add(new StorePriceSummaryDto(
                    storeId,
                    storeName,
                    storeDomain,
                    currentPoint.Price,
                    lowest,
                    highest));
            }
            else
            {
                var storeListings = listings.Where(l => l.StoreId == storeId).ToList();
                var activeListing = storeListings.FirstOrDefault(l => l.InStock && l.CurrentPrice.HasValue) ?? storeListings.FirstOrDefault();
                decimal? currentConverted = null;
                if (activeListing?.CurrentPrice.HasValue == true)
                {
                    currentConverted = ExchangeRateHelper.Convert(activeListing.CurrentPrice.Value, activeListing.Currency, targetCurrency);
                }

                storeSummaries.Add(new StorePriceSummaryDto(
                    storeId,
                    storeName,
                    storeDomain,
                    currentConverted,
                    currentConverted,
                    currentConverted));
            }
        }

        var response = new GetProductPriceHistoryResponse(
            product.Id,
            targetCurrency,
            storeSummaries,
            timeline.OrderBy(p => p.Timestamp).ToList());

        await cacheService.SetAsync(cacheKey, response, CacheDuration, cancellationToken);

        return Result.Ok(response);
    }
}
