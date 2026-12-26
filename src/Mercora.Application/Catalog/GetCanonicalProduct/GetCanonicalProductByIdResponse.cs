namespace Mercora.Application.Catalog.GetCanonicalProduct;

public sealed record CanonicalListingItem(
    Guid ListingId,
    Guid StoreId,
    string StoreName,
    string StoreDomain,
    string StoreSku,
    string Url,
    string RawTitle,
    decimal? CurrentPriceAed,
    decimal? OriginalPriceAed,
    bool InStock,
    string? SellerName,
    bool IsPrimeOrExpress,
    DateTimeOffset LastCrawledAt,
    string Currency = "AED",
    decimal? CurrentPrice = null,
    decimal? OriginalPrice = null,
    string CountryCode = "AE");

public sealed record GetCanonicalProductByIdResponse(
    Guid Id,
    string MasterSku,
    string Title,
    string? Brand,
    string? Model,
    string? EanOrUpc,
    string? Mpn,
    string? CategoryPath,
    string NormalizedSpecsJson,
    decimal? LowestPriceAed,
    decimal? HighestPriceAed,
    IReadOnlyList<CanonicalListingItem> Listings,
    string Currency = "AED",
    decimal? LowestPrice = null,
    decimal? HighestPrice = null,
    decimal? PriceDisparityPercent = null);
