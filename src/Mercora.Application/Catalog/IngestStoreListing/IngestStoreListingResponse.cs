namespace Mercora.Application.Catalog.IngestStoreListing;

public sealed record IngestStoreListingResponse(
    Guid StoreListingId,
    bool IsNewListing,
    bool PriceChanged,
    decimal? CurrentPrice,
    DateTimeOffset LastCrawledAt,
    string Currency = "AED",
    decimal? CurrentPriceUsd = null)
{
    public decimal? CurrentPriceAed => Currency == "AED"
        ? CurrentPrice
        : (CurrentPriceUsd.HasValue ? Math.Round(CurrentPriceUsd.Value * 3.6725m, 2) : null);
}
