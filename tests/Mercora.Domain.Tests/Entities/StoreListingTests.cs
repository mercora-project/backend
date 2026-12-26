using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Shouldly;

namespace Mercora.Domain.Tests.Entities;

public class StoreListingTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_initializes_pending_listing()
    {
        var storeId = Guid.NewGuid();
        var result = StoreListing.Create(
            storeId,
            "B0DGJ99XXX",
            "https://amazon.ae/dp/B0DGJ99XXX",
            "Apple iPhone 16 Pro Max",
            "Apple",
            5000m,
            5099m,
            true,
            "Amazon.ae",
            true,
            "{}",
            Now);

        result.IsSuccess.ShouldBeTrue();
        var listing = result.Value;

        listing.StoreId.ShouldBe(storeId);
        listing.StoreSku.ShouldBe("B0DGJ99XXX");
        listing.CurrentPriceAed.ShouldBe(5000m);
        listing.MatchStatus.ShouldBe(MatchStatus.Pending);
        listing.MatchConfidence.ShouldBeNull();
        listing.CanonicalProductId.ShouldBeNull();
    }

    [Fact]
    public void UpdateCrawlPrice_detects_price_change()
    {
        var listing = StoreListing.Create(
            Guid.NewGuid(), "SKU-1", "https://example.com/p", "Title", "Brand",
            5000m, null, true, null, false, null, Now).Value;

        var changed = listing.UpdateCrawlPrice(4500m, 5000m, true, "Seller", true, Now.AddHours(1));

        changed.ShouldBeTrue();
        listing.CurrentPriceAed.ShouldBe(4500m);
    }

    [Fact]
    public void UpdateCrawlPrice_detects_unchanged_price()
    {
        var listing = StoreListing.Create(
            Guid.NewGuid(), "SKU-1", "https://example.com/p", "Title", "Brand",
            5000m, null, true, null, false, null, Now).Value;

        var changed = listing.UpdateCrawlPrice(5000m, null, true, null, false, Now.AddHours(1));

        changed.ShouldBeFalse();
    }

    [Fact]
    public void MatchTo_updates_status_and_confidence()
    {
        var listing = StoreListing.Create(
            Guid.NewGuid(), "SKU-1", "https://example.com/p", "Title", "Brand",
            5000m, null, true, null, false, null, Now).Value;

        var canonicalId = Guid.NewGuid();
        listing.MatchTo(canonicalId, 0.985m, MatchAlgorithm.ExactBarcode, Now);

        listing.CanonicalProductId.ShouldBe(canonicalId);
        listing.MatchConfidence.ShouldBe(0.985m);
        listing.MatchAlgorithm.ShouldBe(MatchAlgorithm.ExactBarcode);
        listing.MatchStatus.ShouldBe(MatchStatus.AutoMatched);
    }

    [Fact]
    public void Create_supports_multi_currency_and_calculates_usd_benchmark()
    {
        var listing = StoreListing.Create(
            Guid.NewGuid(),
            "NOON-SA-1",
            "https://noon.com/saudi-en/p1",
            "iPhone 16 Pro Saudi",
            "Apple",
            3750m,
            4000m,
            true,
            "Noon KSA",
            true,
            "{}",
            Now,
            currency: "SAR").Value;

        listing.Currency.ShouldBe("SAR");
        listing.CurrentPrice.ShouldBe(3750m);
        listing.OriginalPrice.ShouldBe(4000m);
        listing.CurrentPriceUsd.ShouldBe(1000m);
        listing.OriginalPriceUsd.ShouldBe(1066.67m);
        listing.CurrentPriceAed.ShouldBe(3672.50m);
    }

    [Fact]
    public void UpdateCrawlPrice_isolates_native_price_and_recomputes_usd()
    {
        var listing = StoreListing.Create(
            Guid.NewGuid(),
            "EGY-1",
            "https://noon.com/egypt-en/p1",
            "Galaxy S24 Egypt",
            "Samsung",
            48500m,
            null,
            true,
            "Noon Egypt",
            false,
            "{}",
            Now,
            currency: "EGP").Value;

        listing.CurrentPriceUsd.ShouldBe(1000m);

        var unchanged = listing.UpdateCrawlPrice(48500m, null, true, "Noon Egypt", false, Now.AddHours(1), "EGP");
        unchanged.ShouldBeFalse();

        var changed = listing.UpdateCrawlPrice(53350m, 48500m, true, "Noon Egypt", false, Now.AddHours(2), "EGP");
        changed.ShouldBeTrue();
        listing.CurrentPrice.ShouldBe(53350m);
        listing.CurrentPriceUsd.ShouldBe(1100m);
    }

    [Fact]
    public void Create_treats_non_positive_price_as_unpriced_out_of_stock()
    {
        var listing = StoreListing.Create(
            Guid.NewGuid(),
            "SKU-ZERO",
            "https://example.com/zero",
            "Zero Price Item",
            "Brand",
            0m,
            100m,
            true,
            "Seller",
            false,
            "{}",
            Now).Value;

        listing.CurrentPrice.ShouldBeNull();
        listing.OriginalPrice.ShouldBeNull();
        listing.CurrentPriceUsd.ShouldBeNull();
        listing.OriginalPriceUsd.ShouldBeNull();
        listing.InStock.ShouldBeFalse();
    }

    [Fact]
    public void Create_normalizes_original_price_when_equal_or_lower_than_current_price()
    {
        var listing = StoreListing.Create(
            Guid.NewGuid(),
            "SKU-EQ",
            "https://example.com/eq",
            "Undiscounted Item",
            "Brand",
            250m,
            250m,
            true,
            "Amazon.ae",
            true,
            "{}",
            Now).Value;

        listing.CurrentPrice.ShouldBe(250m);
        listing.OriginalPrice.ShouldBeNull();
        listing.OriginalPriceUsd.ShouldBeNull();
    }

    [Fact]
    public void UpdateCrawlPrice_clears_seller_when_oos_and_preserves_seller_when_in_stock_with_null_seller()
    {
        var listing = StoreListing.Create(
            Guid.NewGuid(),
            "SKU-BB",
            "https://amazon.ae/dp/B001",
            "Buy Box Item",
            "Sony",
            1000m,
            1200m,
            true,
            "Amazon.ae",
            true,
            "{}",
            Now).Value;

        var unchanged = listing.UpdateCrawlPrice(1000m, 1000m, true, null, true, Now.AddHours(1));
        unchanged.ShouldBeFalse();
        listing.SellerName.ShouldBe("Amazon.ae");
        listing.OriginalPrice.ShouldBeNull();

        var wentOos = listing.UpdateCrawlPrice(null, 1200m, true, null, false, Now.AddHours(2));
        wentOos.ShouldBeTrue();
        listing.CurrentPrice.ShouldBeNull();
        listing.OriginalPrice.ShouldBeNull();
        listing.InStock.ShouldBeFalse();
        listing.SellerName.ShouldBeNull();
    }
}

