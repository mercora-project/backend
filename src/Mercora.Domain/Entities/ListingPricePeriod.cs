using Mercora.Domain.Common;

namespace Mercora.Domain.Entities;

public sealed class ListingPricePeriod : Entity<long>
{
    private ListingPricePeriod()
    {
    }

    private ListingPricePeriod(
        Guid storeListingId,
        string currency,
        decimal? price,
        decimal? originalPrice,
        decimal? priceUsd,
        decimal? originalPriceUsd,
        decimal? fxRateUsed,
        decimal? discountPercent,
        bool inStock,
        string? sellerName,
        string? previousSellerName,
        bool isPrimeOrExpress,
        bool? isFirstParty,
        DateTimeOffset startedAt,
        decimal? previousPrice,
        decimal? previousPriceUsd,
        decimal? priceChangePercent,
        bool priceChanged,
        bool stockChanged,
        bool sellerChanged)
    {
        StoreListingId = storeListingId;
        Currency = currency;
        Price = price;
        OriginalPrice = originalPrice;
        PriceUsd = priceUsd;
        OriginalPriceUsd = originalPriceUsd;
        FxRateUsed = fxRateUsed;
        DiscountPercent = discountPercent;
        InStock = inStock;
        SellerName = sellerName;
        PreviousSellerName = previousSellerName;
        IsPrimeOrExpress = isPrimeOrExpress;
        IsFirstParty = isFirstParty;
        StartedAt = startedAt;
        LastConfirmedAt = startedAt;
        EndedAt = null;
        PreviousPrice = previousPrice;
        PreviousPriceUsd = previousPriceUsd;
        PriceChangePercent = priceChangePercent;
        PriceChanged = priceChanged;
        StockChanged = stockChanged;
        SellerChanged = sellerChanged;
        IsCurrent = true;
    }

    public Guid StoreListingId { get; private set; }

    public string Currency { get; private set; } = "AED";

    public decimal? Price { get; private set; }

    public decimal? OriginalPrice { get; private set; }

    public decimal? PriceUsd { get; private set; }

    public decimal? OriginalPriceUsd { get; private set; }

    public decimal? FxRateUsed { get; private set; }

    public decimal? DiscountPercent { get; private set; }

    public bool InStock { get; private set; }

    public string? SellerName { get; private set; }

    public string? PreviousSellerName { get; private set; }

    public bool IsPrimeOrExpress { get; private set; }

    public bool? IsFirstParty { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset LastConfirmedAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public decimal? PreviousPrice { get; private set; }

    public decimal? PreviousPriceUsd { get; private set; }

    public decimal? PriceChangePercent { get; private set; }

    public bool PriceChanged { get; private set; }

    public bool StockChanged { get; private set; }

    public bool SellerChanged { get; private set; }

    public bool IsCurrent { get; private set; }

    public decimal? PriceAed => Currency == "AED"
        ? Price
        : (PriceUsd.HasValue ? Math.Round(PriceUsd.Value * 3.6725m, 2) : null);

    public decimal? OriginalPriceAed => Currency == "AED"
        ? OriginalPrice
        : (OriginalPriceUsd.HasValue ? Math.Round(OriginalPriceUsd.Value * 3.6725m, 2) : null);

    public decimal? PreviousPriceAed => Currency == "AED"
        ? PreviousPrice
        : (PreviousPriceUsd.HasValue ? Math.Round(PreviousPriceUsd.Value * 3.6725m, 2) : null);

    public static Result<ListingPricePeriod> StartNew(
        Guid storeListingId,
        decimal? price = 0m,
        decimal? originalPrice = null,
        bool inStock = true,
        string? sellerName = null,
        decimal? previousPrice = null,
        DateTimeOffset startedAt = default,
        string currency = "AED",
        decimal? priceUsd = null,
        decimal? originalPriceUsd = null,
        decimal? fxRateUsed = null,
        decimal? previousPriceUsd = null,
        decimal? priceAed = null,
        decimal? originalPriceAed = null,
        decimal? previousPriceAed = null,
        bool priceChanged = true,
        bool stockChanged = false,
        bool sellerChanged = false,
        bool isPrimeOrExpress = false,
        bool? isFirstParty = null,
        string? previousSellerName = null)
    {
        if (storeListingId == Guid.Empty)
        {
            return Result.Fail<ListingPricePeriod>(Error.Invalid("Store listing ID is required."));
        }

        var effectivePrice = priceAed ?? price;
        if (!effectivePrice.HasValue && inStock)
        {
            return Result.Fail<ListingPricePeriod>(Error.Invalid("Price is required when listing is in stock."));
        }

        if (effectivePrice.HasValue && effectivePrice.Value < 0)
        {
            return Result.Fail<ListingPricePeriod>(Error.Invalid("Price cannot be negative."));
        }

        var effectiveOriginalPrice = originalPrice ?? originalPriceAed;
        var effectivePreviousPrice = previousPrice ?? previousPriceAed;

        var normalizedCurrency = string.IsNullOrWhiteSpace(currency) ? "AED" : currency.Trim().ToUpperInvariant();
        var rate = fxRateUsed ?? ExchangeRateHelper.GetDefaultFxRate(normalizedCurrency);

        decimal? discountPercent = null;
        if (!effectivePrice.HasValue)
        {
            effectiveOriginalPrice = null;
            originalPriceUsd = null;
        }
        else if (effectiveOriginalPrice.HasValue)
        {
            if (effectiveOriginalPrice.Value > 0 && effectiveOriginalPrice.Value > effectivePrice.Value)
            {
                discountPercent = Math.Round(((effectiveOriginalPrice.Value - effectivePrice.Value) / effectiveOriginalPrice.Value) * 100m, 2);
            }
            else
            {
                effectiveOriginalPrice = null;
                originalPriceUsd = null;
            }
        }

        var calculatedPriceUsd = priceUsd ?? (effectivePrice.HasValue ? ExchangeRateHelper.ConvertToUsd(effectivePrice.Value, normalizedCurrency, rate) : null);
        var calculatedOriginalUsd = originalPriceUsd ?? (effectiveOriginalPrice.HasValue ? ExchangeRateHelper.ConvertToUsd(effectiveOriginalPrice.Value, normalizedCurrency, rate) : null);
        var calculatedPrevUsd = previousPriceUsd ?? (effectivePreviousPrice.HasValue ? ExchangeRateHelper.ConvertToUsd(effectivePreviousPrice.Value, normalizedCurrency, rate) : null);

        decimal? changePercent = null;
        if (priceChanged && effectivePreviousPrice.HasValue && effectivePreviousPrice.Value > 0 && effectivePrice.HasValue)
        {
            changePercent = Math.Round(((effectivePrice.Value - effectivePreviousPrice.Value) / effectivePreviousPrice.Value) * 100m, 2);
        }

        return Result.Ok(new ListingPricePeriod(
            storeListingId,
            normalizedCurrency,
            effectivePrice,
            effectiveOriginalPrice,
            calculatedPriceUsd,
            calculatedOriginalUsd,
            rate,
            discountPercent,
            inStock,
            string.IsNullOrWhiteSpace(sellerName) ? null : sellerName.Trim(),
            string.IsNullOrWhiteSpace(previousSellerName) ? null : previousSellerName.Trim(),
            isPrimeOrExpress,
            isFirstParty,
            RequireUtc(startedAt),
            effectivePreviousPrice,
            calculatedPrevUsd,
            changePercent,
            priceChanged,
            stockChanged,
            sellerChanged));
    }

    public void ConfirmPrice(DateTimeOffset confirmedAt)
    {
        var utc = RequireUtc(confirmedAt);
        if (utc < LastConfirmedAt)
        {
            throw new ArgumentException("Confirmation date cannot move backwards in time.", nameof(confirmedAt));
        }

        LastConfirmedAt = utc;
    }

    public void Close(DateTimeOffset endedAt)
    {
        var utc = RequireUtc(endedAt);
        if (utc < StartedAt)
        {
            throw new ArgumentException("End date cannot be earlier than start date.", nameof(endedAt));
        }

        EndedAt = utc;
        IsCurrent = false;
    }

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
