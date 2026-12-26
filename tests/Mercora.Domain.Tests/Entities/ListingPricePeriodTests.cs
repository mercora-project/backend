using Mercora.Domain.Entities;
using Shouldly;

namespace Mercora.Domain.Tests.Entities;

public class ListingPricePeriodTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void StartNew_calculates_discount_and_price_change_correctly()
    {
        var listingId = Guid.NewGuid();
        var result = ListingPricePeriod.StartNew(
            listingId,
            priceAed: 4500m,
            originalPriceAed: 5000m,
            inStock: true,
            sellerName: "Amazon.ae",
            previousPriceAed: 5000m,
            startedAt: Now);

        result.IsSuccess.ShouldBeTrue();
        var period = result.Value;

        period.StoreListingId.ShouldBe(listingId);
        period.PriceAed.ShouldBe(4500m);
        period.OriginalPriceAed.ShouldBe(5000m);
        period.DiscountPercent.ShouldBe(10.0m);
        period.PriceChangePercent.ShouldBe(-10.0m);
        period.InStock.ShouldBeTrue();
        period.SellerName.ShouldBe("Amazon.ae");
        period.StartedAt.ShouldBe(Now);
        period.LastConfirmedAt.ShouldBe(Now);
        period.EndedAt.ShouldBeNull();
        period.IsCurrent.ShouldBeTrue();
    }

    [Fact]
    public void ConfirmPrice_slides_last_confirmed_timestamp_forward()
    {
        var period = ListingPricePeriod.StartNew(
            Guid.NewGuid(), 4000m, null, true, null, null, Now).Value;

        var later = Now.AddDays(3);
        period.ConfirmPrice(later);

        period.StartedAt.ShouldBe(Now);
        period.LastConfirmedAt.ShouldBe(later);
        period.IsCurrent.ShouldBeTrue();
    }

    [Fact]
    public void Close_sets_end_date_and_marks_period_not_current()
    {
        var period = ListingPricePeriod.StartNew(
            Guid.NewGuid(), 4000m, null, true, null, null, Now).Value;

        var closedAt = Now.AddDays(7);
        period.Close(closedAt);

        period.EndedAt.ShouldBe(closedAt);
        period.IsCurrent.ShouldBeFalse();
    }

    [Fact]
    public void ConfirmPrice_throws_if_timestamp_moves_backwards()
    {
        var period = ListingPricePeriod.StartNew(
            Guid.NewGuid(), 4000m, null, true, null, null, Now).Value;

        Should.Throw<ArgumentException>(() => period.ConfirmPrice(Now.AddMinutes(-5)));
    }

    [Fact]
    public void StartNew_fails_if_price_is_negative()
    {
        var result = ListingPricePeriod.StartNew(
            Guid.NewGuid(), -10m, null, true, null, null, Now);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void StartNew_supports_multi_currency_and_calculates_usd_and_rates()
    {
        var period = ListingPricePeriod.StartNew(
            Guid.NewGuid(),
            price: 3750m,
            originalPrice: 4500m,
            inStock: true,
            sellerName: "Amazon KSA",
            previousPrice: 4000m,
            startedAt: Now,
            currency: "SAR").Value;

        period.Currency.ShouldBe("SAR");
        period.Price.ShouldBe(3750m);
        period.OriginalPrice.ShouldBe(4500m);
        period.FxRateUsed.ShouldBe(3.750000m);
        period.PriceUsd.ShouldBe(1000m);
        period.OriginalPriceUsd.ShouldBe(1200m);
        period.PreviousPrice.ShouldBe(4000m);
        period.PreviousPriceUsd.ShouldBe(1066.67m);
        period.DiscountPercent.ShouldBe(16.67m);
        period.PriceChangePercent.ShouldBe(-6.25m);
        period.PriceAed.ShouldBe(3672.50m);
    }

    [Fact]
    public void StartNew_allows_null_price_when_out_of_stock()
    {
        var result = ListingPricePeriod.StartNew(
            Guid.NewGuid(),
            price: null,
            originalPrice: null,
            inStock: false,
            sellerName: "Amazon.ae",
            previousPrice: 1000m,
            startedAt: Now,
            currency: "AED",
            priceChanged: false,
            stockChanged: true);

        result.IsSuccess.ShouldBeTrue();
        var period = result.Value;
        period.Price.ShouldBeNull();
        period.PriceAed.ShouldBeNull();
        period.PriceUsd.ShouldBeNull();
        period.InStock.ShouldBeFalse();
        period.StockChanged.ShouldBeTrue();
        period.PriceChanged.ShouldBeFalse();
        period.PriceChangePercent.ShouldBeNull();
    }

    [Fact]
    public void StartNew_rejects_null_price_when_in_stock()
    {
        var result = ListingPricePeriod.StartNew(
            Guid.NewGuid(),
            price: null,
            originalPrice: null,
            inStock: true,
            startedAt: Now);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void StartNew_normalizes_original_price_and_discount_to_null_when_equal_to_price()
    {
        var result = ListingPricePeriod.StartNew(
            Guid.NewGuid(),
            price: 1999m,
            originalPrice: 1999m,
            inStock: true,
            startedAt: Now);

        result.IsSuccess.ShouldBeTrue();
        var period = result.Value;
        period.OriginalPrice.ShouldBeNull();
        period.OriginalPriceUsd.ShouldBeNull();
        period.DiscountPercent.ShouldBeNull();
    }
}

