namespace Mercora.Application.Catalog.GetProductPriceHistory;

public sealed record PricePointDto(
    DateTimeOffset Timestamp,
    Guid StoreId,
    string StoreName,
    string StoreDomain,
    string StoreSku,
    decimal Price,
    decimal? OriginalPrice,
    decimal? PreviousPrice,
    decimal? PriceChangePercent,
    bool InStock,
    bool IsCurrent);

public sealed record StorePriceSummaryDto(
    Guid StoreId,
    string StoreName,
    string StoreDomain,
    decimal? CurrentPrice,
    decimal? LowestPrice,
    decimal? HighestPrice);

public sealed record GetProductPriceHistoryResponse(
    Guid CanonicalProductId,
    string Currency,
    IReadOnlyList<StorePriceSummaryDto> Stores,
    IReadOnlyList<PricePointDto> Timeline);
