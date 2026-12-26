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
        var countryFilter = ParseCountryFilter(query.Country);
        var cacheKey = countryFilter.Count == 0
            ? $"product_price_history:{query.CanonicalProductId}:{targetCurrency}"
            : $"product_price_history:{query.CanonicalProductId}:{targetCurrency}:{string.Join(",", countryFilter.OrderBy(c => c, StringComparer.OrdinalIgnoreCase))}";

        var cached = await cacheService.GetAsync<GetProductPriceHistoryResponse>(cacheKey, cancellationToken);
        if (cached is not null)
        {
            return Result.Ok(cached);
        }

        var product = await canonicalProducts.GetActiveByIdResolvingMergeAsync(query.CanonicalProductId, cancellationToken);
        if (product is null)
        {
            return Result.Fail<GetProductPriceHistoryResponse>(Error.NotFound("Canonical product not found."));
        }

        var allListings = await canonicalProducts.GetListingsForCanonicalProductAsync(product.Id, cancellationToken);
        var periods = await storeListingRepository.GetPricePeriodsForCanonicalProductAsync(product.Id, cancellationToken);
        var stores = (await storeRepository.GetAllAsync(cancellationToken)).ToDictionary(s => s.Id);

        var listings = countryFilter.Count == 0
            ? allListings
            : allListings
                .Where(l => stores.TryGetValue(l.StoreId, out var store) && countryFilter.Contains(store.CountryCode))
                .ToList();

        var listingsById = listings.ToDictionary(l => l.Id);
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
            var countryCode = store?.CountryCode ?? "AE";

            decimal? convertedPrice = period.Price.HasValue
                ? ExchangeRateHelper.Convert(period.Price.Value, period.Currency, targetCurrency)
                : null;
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
                period.IsCurrent,
                countryCode,
                period.SellerName,
                period.IsFirstParty,
                period.PriceChanged,
                period.StockChanged,
                period.SellerChanged));
        }

        var storeSummaries = new List<StorePriceSummaryDto>();
        var distinctStoreIds = listings.Select(l => l.StoreId).Distinct().ToList();

        foreach (var storeId in distinctStoreIds)
        {
            stores.TryGetValue(storeId, out var store);
            var storeName = store?.Name ?? "Partner Store";
            var storeDomain = store?.Domain ?? string.Empty;
            var countryCode = store?.CountryCode ?? "AE";

            var storePoints = timeline.Where(p => p.StoreId == storeId).ToList();
            if (storePoints.Count > 0)
            {
                var currentPoint = storePoints.LastOrDefault(p => p.IsCurrent) ?? storePoints.Last();
                var pricedValues = storePoints.Where(p => p.Price.HasValue).Select(p => p.Price!.Value).ToList();
                var lowest = pricedValues.Count > 0 ? pricedValues.Min() : (decimal?)null;
                var highest = pricedValues.Count > 0 ? pricedValues.Max() : (decimal?)null;

                storeSummaries.Add(new StorePriceSummaryDto(
                    storeId,
                    storeName,
                    storeDomain,
                    currentPoint.Price,
                    lowest,
                    highest,
                    countryCode));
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
                    currentConverted,
                    countryCode));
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

    private static HashSet<string> ParseCountryFilter(string? country)
    {
        if (string.IsNullOrWhiteSpace(country))
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        return country
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(c => c.ToUpperInvariant())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
