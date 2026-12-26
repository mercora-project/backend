using Mercora.Domain.Common;
using Mercora.Domain.Enums;

namespace Mercora.Domain.Entities;

public sealed class StoreListing : Entity<Guid>
{
    private StoreListing()
    {
    }

    private StoreListing(
        Guid id,
        Guid storeId,
        string storeSku,
        string url,
        string rawTitle,
        string? rawBrand,
        string currency,
        decimal? currentPrice,
        decimal? originalPrice,
        decimal? currentPriceUsd,
        decimal? originalPriceUsd,
        bool inStock,
        string? sellerName,
        bool isPrimeOrExpress,
        string rawAttributesJson,
        DateTimeOffset now)
    {
        Id = id;
        StoreId = storeId;
        StoreSku = storeSku;
        Url = url;
        RawTitle = rawTitle;
        RawBrand = rawBrand;
        Currency = currency;
        CurrentPrice = currentPrice;
        OriginalPrice = originalPrice;
        CurrentPriceUsd = currentPriceUsd;
        OriginalPriceUsd = originalPriceUsd;
        InStock = inStock;
        SellerName = sellerName;
        IsPrimeOrExpress = isPrimeOrExpress;
        MatchStatus = MatchStatus.Pending;
        RawAttributesJson = rawAttributesJson;
        LastCrawledAt = now;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid StoreId { get; private set; }

    public Guid? CanonicalProductId { get; private set; }

    public string StoreSku { get; private set; } = null!;

    public string Url { get; private set; } = null!;

    public string RawTitle { get; private set; } = null!;

    public string? RawBrand { get; private set; }

    public string Currency { get; private set; } = "AED";

    public decimal? CurrentPrice { get; private set; }

    public decimal? OriginalPrice { get; private set; }

    public decimal? CurrentPriceUsd { get; private set; }

    public decimal? OriginalPriceUsd { get; private set; }

    public decimal? CurrentPriceAed => Currency == "AED"
        ? CurrentPrice
        : (CurrentPriceUsd.HasValue ? Math.Round(CurrentPriceUsd.Value * 3.6725m, 2) : null);

    public decimal? OriginalPriceAed => Currency == "AED"
        ? OriginalPrice
        : (OriginalPriceUsd.HasValue ? Math.Round(OriginalPriceUsd.Value * 3.6725m, 2) : null);

    public bool InStock { get; private set; }

    public string? SellerName { get; private set; }

    public bool IsPrimeOrExpress { get; private set; }

    public MatchStatus MatchStatus { get; private set; }

    public decimal? MatchConfidence { get; private set; }

    public MatchAlgorithm? MatchAlgorithm { get; private set; }

    public string RawAttributesJson { get; private set; } = "{}";

    public DateTimeOffset LastCrawledAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<StoreListing> Create(
        Guid storeId,
        string? storeSku,
        string? url,
        string? rawTitle,
        string? rawBrand,
        decimal? initialPrice,
        decimal? originalPrice,
        bool inStock,
        string? sellerName,
        bool isPrimeOrExpress,
        string? rawAttributesJson,
        DateTimeOffset now,
        string currency = "AED",
        decimal? initialPriceUsd = null,
        decimal? originalPriceUsd = null,
        decimal? customFxRate = null)
    {
        if (storeId == Guid.Empty)
        {
            return Result.Fail<StoreListing>(Error.Invalid("Store ID is required."));
        }

        if (string.IsNullOrWhiteSpace(storeSku))
        {
            return Result.Fail<StoreListing>(Error.Invalid("Store SKU is required."));
        }

        if (string.IsNullOrWhiteSpace(url))
        {
            return Result.Fail<StoreListing>(Error.Invalid("Listing URL is required."));
        }

        if (string.IsNullOrWhiteSpace(rawTitle))
        {
            return Result.Fail<StoreListing>(Error.Invalid("Raw title is required."));
        }

        var normalizedPrice = initialPrice is <= 0 ? null : initialPrice;
        var normalizedOriginalPrice = originalPrice;
        var normalizedPriceUsd = initialPriceUsd;
        var normalizedOriginalPriceUsd = originalPriceUsd;
        var normalizedInStock = inStock;

        if (!normalizedPrice.HasValue)
        {
            normalizedInStock = false;
            normalizedOriginalPrice = null;
            normalizedPriceUsd = null;
            normalizedOriginalPriceUsd = null;
        }
        else if (normalizedOriginalPrice.HasValue && normalizedOriginalPrice.Value <= normalizedPrice.Value)
        {
            normalizedOriginalPrice = null;
            normalizedOriginalPriceUsd = null;
        }

        var normalizedCurrency = string.IsNullOrWhiteSpace(currency) ? "AED" : currency.Trim().ToUpperInvariant();
        var priceUsd = normalizedPriceUsd ?? (normalizedPrice.HasValue ? ExchangeRateHelper.ConvertToUsd(normalizedPrice.Value, normalizedCurrency, customFxRate) : null);
        var origPriceUsd = normalizedOriginalPriceUsd ?? (normalizedOriginalPrice.HasValue ? ExchangeRateHelper.ConvertToUsd(normalizedOriginalPrice.Value, normalizedCurrency, customFxRate) : null);

        return Result.Ok(new StoreListing(
            Guid.NewGuid(),
            storeId,
            storeSku.Trim(),
            url.Trim(),
            rawTitle.Trim(),
            NormalizeOptional(rawBrand),
            normalizedCurrency,
            normalizedPrice,
            normalizedOriginalPrice,
            priceUsd,
            origPriceUsd,
            normalizedInStock,
            NormalizeOptional(sellerName),
            isPrimeOrExpress,
            string.IsNullOrWhiteSpace(rawAttributesJson) ? "{}" : rawAttributesJson.Trim(),
            RequireUtc(now)));
    }

    public bool UpdateCrawlPrice(
        decimal? newPrice,
        decimal? originalPrice,
        bool inStock,
        string? sellerName,
        bool isPrimeOrExpress,
        DateTimeOffset crawledAt,
        string? currency = null,
        decimal? newPriceUsd = null,
        decimal? originalPriceUsd = null,
        decimal? customFxRate = null)
    {
        var normalizedCurrency = string.IsNullOrWhiteSpace(currency) ? Currency : currency.Trim().ToUpperInvariant();
        var normalizedPrice = newPrice is <= 0 ? null : newPrice;
        var normalizedOriginalPrice = originalPrice;
        var normalizedPriceUsd = newPriceUsd;
        var normalizedOriginalPriceUsd = originalPriceUsd;
        var normalizedInStock = inStock;

        if (!normalizedPrice.HasValue)
        {
            normalizedInStock = false;
            normalizedOriginalPrice = null;
            normalizedPriceUsd = null;
            normalizedOriginalPriceUsd = null;
        }
        else if (normalizedOriginalPrice.HasValue && normalizedOriginalPrice.Value <= normalizedPrice.Value)
        {
            normalizedOriginalPrice = null;
            normalizedOriginalPriceUsd = null;
        }

        var priceChanged = CurrentPrice != normalizedPrice || Currency != normalizedCurrency;

        CurrentPrice = normalizedPrice;
        OriginalPrice = normalizedOriginalPrice;
        Currency = normalizedCurrency;
        CurrentPriceUsd = normalizedPriceUsd ?? (normalizedPrice.HasValue ? ExchangeRateHelper.ConvertToUsd(normalizedPrice.Value, Currency, customFxRate) : null);
        OriginalPriceUsd = normalizedOriginalPriceUsd ?? (normalizedOriginalPrice.HasValue ? ExchangeRateHelper.ConvertToUsd(normalizedOriginalPrice.Value, Currency, customFxRate) : null);
        InStock = normalizedInStock;
        SellerName = normalizedInStock
            ? NormalizeOptional(sellerName) ?? SellerName
            : NormalizeOptional(sellerName);
        IsPrimeOrExpress = isPrimeOrExpress;
        LastCrawledAt = RequireUtc(crawledAt);
        Touch(crawledAt);

        return priceChanged;
    }

    public void TouchCrawl(DateTimeOffset crawledAt)
    {
        LastCrawledAt = RequireUtc(crawledAt);
        Touch(crawledAt);
    }

    public void MatchTo(Guid canonicalProductId, decimal confidence, MatchAlgorithm algorithm, DateTimeOffset now)
    {
        if (canonicalProductId == Guid.Empty)
        {
            throw new ArgumentException("Canonical product ID cannot be empty.", nameof(canonicalProductId));
        }

        CanonicalProductId = canonicalProductId;
        MatchConfidence = Math.Clamp(confidence, 0.000m, 1.000m);
        MatchAlgorithm = algorithm;
        MatchStatus = MatchStatus.AutoMatched;
        Touch(now);
    }

    public void ConfirmMatch(DateTimeOffset now)
    {
        if (CanonicalProductId == null)
        {
            throw new InvalidOperationException("Cannot confirm match without a linked canonical product.");
        }

        MatchStatus = MatchStatus.Confirmed;
        Touch(now);
    }

    public void FlagForReview(decimal confidence, MatchAlgorithm algorithm, DateTimeOffset now)
    {
        MatchConfidence = Math.Clamp(confidence, 0.000m, 1.000m);
        MatchAlgorithm = algorithm;
        MatchStatus = MatchStatus.ManualReview;
        Touch(now);
    }

    public void Unmatch(DateTimeOffset now)
    {
        CanonicalProductId = null;
        MatchConfidence = null;
        MatchAlgorithm = null;
        MatchStatus = MatchStatus.Pending;
        Touch(now);
    }

    public void RejectMatch(DateTimeOffset now)
    {
        CanonicalProductId = null;
        MatchStatus = MatchStatus.Rejected;
        Touch(now);
    }

    public void UpdateAttributes(string rawAttributesJson, DateTimeOffset now)
    {
        RawAttributesJson = string.IsNullOrWhiteSpace(rawAttributesJson) ? "{}" : rawAttributesJson.Trim();
        Touch(now);
    }

    private void Touch(DateTimeOffset now) => UpdatedAt = RequireUtc(now);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
