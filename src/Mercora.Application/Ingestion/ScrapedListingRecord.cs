namespace Mercora.Application.Ingestion;

public sealed record ScrapedListingRecord(
    Guid StoreId,
    string StoreSku,
    string Url,
    string RawTitle,
    string? RawBrand,
    decimal? CurrentPrice,
    decimal? OriginalPrice,
    bool InStock,
    string? SellerName,
    bool IsPrimeOrExpress,
    string RawAttributesJson,
    DateTimeOffset CrawledAt,
    string Currency = "AED",
    decimal? CurrentPriceUsd = null,
    decimal? OriginalPriceUsd = null,
    decimal? FxRateUsed = null)
{
    public decimal? CurrentPriceAed => Currency == "AED"
        ? CurrentPrice
        : (CurrentPriceUsd.HasValue ? Math.Round(CurrentPriceUsd.Value * 3.6725m, 2) : null);

    public decimal? OriginalPriceAed => Currency == "AED"
        ? OriginalPrice
        : (OriginalPriceUsd.HasValue ? Math.Round(OriginalPriceUsd.Value * 3.6725m, 2) : null);
}

public sealed record BulkListingIngestionResult(
    int TotalProcessed,
    int NewListingsCreated,
    int ExistingListingsUpdated,
    int PricesConfirmed,
    int PricePeriodsOpened);
