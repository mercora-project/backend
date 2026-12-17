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
        var cacheKey = $"canonical_product:{query.Id}:{targetCurrency}";
        var cached = await cacheService.GetAsync<GetCanonicalProductByIdResponse>(cacheKey, cancellationToken);
        if (cached is not null)
        {
            return Result.Ok(cached);
        }

        var product = await canonicalProducts.GetByIdAsync(query.Id, cancellationToken);
        if (product is null)
        {
            return Result.Fail<GetCanonicalProductByIdResponse>(Error.NotFound("Canonical product not found."));
        }

        var listings = await canonicalProducts.GetListingsForCanonicalProductAsync(query.Id, cancellationToken);

        IReadOnlyDictionary<Guid, Mercora.Domain.Entities.Store> stores = storeRepository is not null
            ? (await storeRepository.GetAllAsync(cancellationToken)).ToDictionary(s => s.Id)
            : new Dictionary<Guid, Mercora.Domain.Entities.Store>();

        var inStockPrices = listings
            .Where(l => l.InStock && l.CurrentPriceAed.HasValue)
            .Select(l => l.CurrentPriceAed!.Value)
            .ToList();

        decimal? lowestPrice = inStockPrices.Count > 0 ? inStockPrices.Min() : null;
        decimal? highestPrice = inStockPrices.Count > 0 ? inStockPrices.Max() : null;

        var lowestConverted = lowestPrice.HasValue ? ExchangeRateHelper.Convert(lowestPrice.Value, "AED", targetCurrency) : (decimal?)null;
        var highestConverted = highestPrice.HasValue ? ExchangeRateHelper.Convert(highestPrice.Value, "AED", targetCurrency) : (decimal?)null;

        decimal? disparity = highestConverted.HasValue && highestConverted.Value > 0 && lowestConverted.HasValue
            ? Math.Round(((highestConverted.Value - lowestConverted.Value) / highestConverted.Value) * 100m, 1)
            : null;

        var listingItems = listings.Select(l =>
        {
            stores.TryGetValue(l.StoreId, out var store);
            var storeName = store?.Name ?? "Partner Store";
            var storeDomain = store?.Domain ?? "";
            var curPrice = l.CurrentPriceAed.HasValue ? ExchangeRateHelper.Convert(l.CurrentPriceAed.Value, "AED", targetCurrency) : (decimal?)null;
            var origPrice = l.OriginalPriceAed.HasValue ? ExchangeRateHelper.Convert(l.OriginalPriceAed.Value, "AED", targetCurrency) : (decimal?)null;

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
                origPrice);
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
}
