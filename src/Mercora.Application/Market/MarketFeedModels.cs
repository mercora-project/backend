namespace Mercora.Application.Market;

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    long TotalCount,
    int Page,
    int PageSize);

public sealed record MarketChangeEventDto(
    long PeriodId,
    Guid StoreListingId,
    Guid? CanonicalProductId,
    string? MasterSku,
    string ProductTitle,
    string? Brand,
    Guid StoreId,
    string StoreName,
    string CountryCode,
    string StoreSku,
    string Url,
    DateTimeOffset OccurredAt,
    string Currency,
    decimal? Price,
    decimal? PreviousPrice,
    decimal? PriceChangePercent,
    bool InStock,
    string? SellerName,
    string? PreviousSellerName,
    bool? IsFirstParty,
    bool PriceChanged,
    bool StockChanged,
    bool SellerChanged,
    IReadOnlyList<string> EventTypes);

public sealed record MarketChangesQuery(
    string? EventType = null,
    DateTimeOffset? Since = null,
    string? Country = null,
    Guid? StoreId = null,
    string? Brand = null,
    Guid? CanonicalProductId = null,
    decimal? MinDropPercent = null,
    string Currency = "AED",
    int Page = 1,
    int PageSize = 50);

public sealed record PriceDisparityItemDto(
    Guid CanonicalProductId,
    string MasterSku,
    string Title,
    string? Brand,
    string? CategoryPath,
    string Currency,
    decimal LowestPrice,
    decimal HighestPrice,
    decimal SpreadAmount,
    decimal PriceDisparityPercent,
    int InStockStoreCount,
    string LowestStoreName,
    string LowestCountryCode,
    string HighestStoreName,
    string HighestCountryCode,
    IReadOnlyList<string> Countries);

public sealed record PriceDisparityQuery(
    string? Country = null,
    string? Brand = null,
    string? Category = null,
    int MinStores = 2,
    decimal? MinDisparityPercent = null,
    string Currency = "AED",
    int Page = 1,
    int PageSize = 20);

public sealed record BuyBoxLossItemDto(
    long PeriodId,
    Guid StoreListingId,
    Guid? CanonicalProductId,
    string? MasterSku,
    string ProductTitle,
    string? Brand,
    Guid StoreId,
    string StoreName,
    string CountryCode,
    string StoreSku,
    string Url,
    DateTimeOffset OccurredAt,
    string? LostBySeller,
    string? WonBySeller,
    bool? NewWinnerIsFirstParty,
    string Currency,
    decimal? Price,
    decimal? PreviousPrice,
    decimal? PriceChangePercent,
    bool InStock);

public sealed record BuyBoxLossesQuery(
    string? Seller = null,
    bool FirstPartyLostOnly = false,
    DateTimeOffset? Since = null,
    string? Country = null,
    Guid? StoreId = null,
    string? Brand = null,
    string Currency = "AED",
    int Page = 1,
    int PageSize = 50);

public static class MarketEventClassifier
{
    private static readonly HashSet<string> ValidEventTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "price_drop",
        "price_increase",
        "out_of_stock",
        "restock",
        "buybox_change"
    };

    public static bool IsValidEventType(string? eventType)
        => string.IsNullOrWhiteSpace(eventType) || ValidEventTypes.Contains(eventType.Trim());

    public static IReadOnlyList<string> Classify(
        bool priceChanged,
        decimal? priceChangePercent,
        bool stockChanged,
        bool inStock,
        bool sellerChanged)
    {
        var tags = new List<string>(3);
        if (priceChanged && priceChangePercent is < 0)
        {
            tags.Add("price_drop");
        }
        else if (priceChanged && priceChangePercent is > 0)
        {
            tags.Add("price_increase");
        }

        if (stockChanged)
        {
            tags.Add(inStock ? "restock" : "out_of_stock");
        }

        if (sellerChanged)
        {
            tags.Add("buybox_change");
        }

        return tags;
    }
}
