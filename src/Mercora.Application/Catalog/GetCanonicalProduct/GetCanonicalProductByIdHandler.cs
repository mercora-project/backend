using Mercora.Application.Abstractions;
using Mercora.Domain.Common;

namespace Mercora.Application.Catalog.GetCanonicalProduct;

public sealed class GetCanonicalProductByIdHandler(
    ICanonicalProductRepository canonicalProducts,
    ICacheService cacheService,
    IStoreRepository? storeRepository = null)
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    public async Task<Result<GetCanonicalProductByIdResponse>> HandleAsync(
        GetCanonicalProductByIdQuery query,
        CancellationToken cancellationToken)
    {
        if (query.Id == Guid.Empty)
        {
            return Result.Fail<GetCanonicalProductByIdResponse>(Error.Invalid("Canonical product ID is required."));
        }

        var targetCurrency = string.IsNullOrWhiteSpace(query.Currency) ? "AED" : query.Currency.Trim().ToUpperInvariant();
        var countryFilter = ParseCountryFilter(query.Country);
        var cacheKey = countryFilter.Count == 0
            ? $"canonical_product:{query.Id}:{targetCurrency}"
            : $"canonical_product:{query.Id}:{targetCurrency}:{string.Join(",", countryFilter.OrderBy(c => c, StringComparer.OrdinalIgnoreCase))}";

        var cached = await cacheService.GetAsync<GetCanonicalProductByIdResponse>(cacheKey, cancellationToken);
        if (cached is not null)
        {
            return Result.Ok(cached);
        }

        var product = await canonicalProducts.GetActiveByIdResolvingMergeAsync(query.Id, cancellationToken);
        if (product is null)
        {
            return Result.Fail<GetCanonicalProductByIdResponse>(Error.NotFound("Canonical product not found."));
        }

        var allListings = await canonicalProducts.GetListingsForCanonicalProductAsync(product.Id, cancellationToken);

        IReadOnlyDictionary<Guid, Domain.Entities.Store> stores = storeRepository is not null
            ? (await storeRepository.GetAllAsync(cancellationToken)).ToDictionary(s => s.Id)
            : new Dictionary<Guid, Domain.Entities.Store>();

        var listings = countryFilter.Count == 0
            ? allListings
            : allListings
                .Where(l => stores.TryGetValue(l.StoreId, out var store) && countryFilter.Contains(store.CountryCode))
                .ToList();

        var inStockPricesAed = listings
            .Where(l => l.InStock && l.CurrentPriceAed.HasValue)
            .Select(l => l.CurrentPriceAed!.Value)
            .ToList();

        var inStockPricesTarget = listings
            .Where(l => l.InStock && l.CurrentPrice.HasValue)
            .Select(l => ExchangeRateHelper.Convert(l.CurrentPrice!.Value, l.Currency, targetCurrency))
            .ToList();

        decimal? lowestPrice = inStockPricesAed.Count > 0 ? inStockPricesAed.Min() : null;
        decimal? highestPrice = inStockPricesAed.Count > 0 ? inStockPricesAed.Max() : null;

        decimal? lowestConverted = inStockPricesTarget.Count > 0 ? inStockPricesTarget.Min() : null;
        decimal? highestConverted = inStockPricesTarget.Count > 0 ? inStockPricesTarget.Max() : null;

        decimal? disparity = highestConverted.HasValue && highestConverted.Value > 0 && lowestConverted.HasValue
            ? Math.Round(((highestConverted.Value - lowestConverted.Value) / highestConverted.Value) * 100m, 1)
            : null;

        var listingItems = listings.Select(l =>
        {
            stores.TryGetValue(l.StoreId, out var store);
            var storeName = store?.Name ?? "Partner Store";
            var storeDomain = store?.Domain ?? "";
            var countryCode = store?.CountryCode ?? "AE";
            var curPrice = l.CurrentPrice.HasValue ? ExchangeRateHelper.Convert(l.CurrentPrice.Value, l.Currency, targetCurrency) : (decimal?)null;
            var origPrice = l.OriginalPrice.HasValue ? ExchangeRateHelper.Convert(l.OriginalPrice.Value, l.Currency, targetCurrency) : (decimal?)null;

            return new CanonicalListingItem(
                l.Id,
                l.StoreId,
                storeName,
                storeDomain,
                l.StoreSku,
                l.Url,
                l.RawTitle,
                l.CurrentPriceAed,
                l.OriginalPriceAed,
                l.InStock,
                l.SellerName,
                l.IsPrimeOrExpress,
                l.LastCrawledAt,
                targetCurrency,
                curPrice,
                origPrice,
                countryCode);
        }).ToList();

        var response = new GetCanonicalProductByIdResponse(
            product.Id,
            product.MasterSku,
            product.Title,
            product.Brand,
            product.Model,
            product.EanOrUpc,
            product.Mpn,
            product.CategoryPath,
            product.NormalizedSpecsJson,
            lowestPrice,
            highestPrice,
            listingItems,
            targetCurrency,
            lowestConverted,
            highestConverted,
            disparity);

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
