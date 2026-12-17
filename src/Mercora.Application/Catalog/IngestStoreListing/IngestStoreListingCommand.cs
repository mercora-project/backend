namespace Mercora.Application.Catalog.IngestStoreListing;

public sealed record IngestStoreListingCommand
{
    public Guid StoreId { get; init; }
    public string StoreSku { get; init; } = null!;
    public string Url { get; init; } = null!;
    public string RawTitle { get; init; } = null!;
    public string? RawBrand { get; init; }
    public decimal? CurrentPrice { get; init; }
    public decimal? OriginalPrice { get; init; }
    public bool InStock { get; init; }
    public string? SellerName { get; init; }
    public bool IsPrimeOrExpress { get; init; }
    public string? RawAttributesJson { get; init; }
    public DateTimeOffset CrawledAt { get; init; }
    public string Currency { get; init; } = "AED";
    public decimal? CurrentPriceUsd { get; init; }
    public decimal? OriginalPriceUsd { get; init; }
    public decimal? FxRateUsed { get; init; }

    public decimal? CurrentPriceAed
    {
        get => Currency == "AED" ? CurrentPrice : (CurrentPriceUsd.HasValue ? Math.Round(CurrentPriceUsd.Value * 3.6725m, 2) : null);
        init => CurrentPrice = value;
    }

    public decimal? OriginalPriceAed
    {
        get => Currency == "AED" ? OriginalPrice : (OriginalPriceUsd.HasValue ? Math.Round(OriginalPriceUsd.Value * 3.6725m, 2) : null);
        init => OriginalPrice = value;
    }

    public IngestStoreListingCommand()
    {
    }

    public IngestStoreListingCommand(
        Guid StoreId,
        string StoreSku,
        string Url,
        string RawTitle,
        string? RawBrand = null,
        decimal? CurrentPrice = null,
        decimal? OriginalPrice = null,
        bool InStock = true,
        string? SellerName = null,
        bool IsPrimeOrExpress = false,
        string? RawAttributesJson = null,
        DateTimeOffset CrawledAt = default,
        string Currency = "AED",
        decimal? CurrentPriceUsd = null,
        decimal? OriginalPriceUsd = null,
        decimal? FxRateUsed = null,
        decimal? CurrentPriceAed = null,
        decimal? OriginalPriceAed = null)
    {
        this.StoreId = StoreId;
        this.StoreSku = StoreSku;
        this.Url = Url;
        this.RawTitle = RawTitle;
        this.RawBrand = RawBrand;
        this.Currency = string.IsNullOrWhiteSpace(Currency) ? "AED" : Currency.Trim().ToUpperInvariant();
        this.CurrentPrice = CurrentPrice ?? CurrentPriceAed;
        this.OriginalPrice = OriginalPrice ?? OriginalPriceAed;
        this.CurrentPriceUsd = CurrentPriceUsd;
        this.OriginalPriceUsd = OriginalPriceUsd;
        this.FxRateUsed = FxRateUsed;
        this.InStock = InStock;
        this.SellerName = SellerName;
        this.IsPrimeOrExpress = IsPrimeOrExpress;
        this.RawAttributesJson = RawAttributesJson;
        this.CrawledAt = CrawledAt;
    }
}
