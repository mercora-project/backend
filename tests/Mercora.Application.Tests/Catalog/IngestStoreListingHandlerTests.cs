using Mercora.Application.Catalog.IngestStoreListing;
using Mercora.Application.Tests.Fakes;
using Shouldly;

namespace Mercora.Application.Tests.Catalog;

public class IngestStoreListingHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Ingests_new_listing_and_creates_initial_price_period()
    {
        var repo = new FakeStoreListingRepository();
        var handler = new IngestStoreListingHandler(new IngestStoreListingValidator(), repo);
        var storeId = Guid.NewGuid();

        var command = new IngestStoreListingCommand(
            storeId,
            "SKU-AMZ-101",
            "https://amazon.ae/dp/B01",
            "Sony WH-1000XM5 Headphones",
            "Sony",
            CurrentPriceAed: 1199.00m,
            OriginalPriceAed: 1499.00m,
            InStock: true,
            SellerName: "Amazon.ae",
            IsPrimeOrExpress: true,
            RawAttributesJson: "{\"color\":\"Black\"}",
            CrawledAt: Now);

        var result = await handler.HandleAsync(command, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.IsNewListing.ShouldBeTrue();
        result.Value.PriceChanged.ShouldBeTrue();
        result.Value.CurrentPriceAed.ShouldBe(1199.00m);

        repo.Listings.Count.ShouldBe(1);
        repo.PricePeriods.Count.ShouldBe(1);

        var period = repo.PricePeriods[0];
        period.PriceAed.ShouldBe(1199.00m);
        period.OriginalPriceAed.ShouldBe(1499.00m);
        period.IsCurrent.ShouldBeTrue();
        period.StartedAt.ShouldBe(Now);
        period.LastConfirmedAt.ShouldBe(Now);
        period.EndedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Sliding_window_unchanged_price_crawl_creates_zero_new_rows()
    {
        var repo = new FakeStoreListingRepository();
        var handler = new IngestStoreListingHandler(new IngestStoreListingValidator(), repo);
        var storeId = Guid.NewGuid();

        var initialCommand = new IngestStoreListingCommand(
            storeId,
            "SKU-NOON-202",
            "https://noon.com/p-202",
            "Apple iPad Air 11-inch M2",
            "Apple",
            CurrentPriceAed: 2499.00m,
            OriginalPriceAed: null,
            InStock: true,
            SellerName: "Noon",
            IsPrimeOrExpress: true,
            RawAttributesJson: null,
            CrawledAt: Now);

        await handler.HandleAsync(initialCommand, CancellationToken.None);
        repo.PricePeriods.Count.ShouldBe(1);

        var nextDay = Now.AddDays(1);
        var repeatCommand = initialCommand with { CrawledAt = nextDay };

        var repeatResult = await handler.HandleAsync(repeatCommand, CancellationToken.None);

        repeatResult.IsSuccess.ShouldBeTrue();
        repeatResult.Value.IsNewListing.ShouldBeFalse();
        repeatResult.Value.PriceChanged.ShouldBeFalse();

        repo.PricePeriods.Count.ShouldBe(1);
        var activePeriod = repo.PricePeriods[0];
        activePeriod.StartedAt.ShouldBe(Now);
        activePeriod.LastConfirmedAt.ShouldBe(nextDay);
        activePeriod.IsCurrent.ShouldBeTrue();
    }

    [Fact]
    public async Task Price_drop_closes_current_period_and_creates_new_period()
    {
        var repo = new FakeStoreListingRepository();
        var handler = new IngestStoreListingHandler(new IngestStoreListingValidator(), repo);
        var storeId = Guid.NewGuid();

        var day1Command = new IngestStoreListingCommand(
            storeId,
            "SKU-SHARAF-303",
            "https://sharafdg.com/p-303",
            "Dyson V15 Detect Vacuum",
            "Dyson",
            CurrentPriceAed: 2899.00m,
            OriginalPriceAed: 3299.00m,
            InStock: true,
            SellerName: "Sharaf DG",
            IsPrimeOrExpress: false,
            RawAttributesJson: null,
            CrawledAt: Now);

        await handler.HandleAsync(day1Command, CancellationToken.None);
        repo.PricePeriods.Count.ShouldBe(1);

        var day5 = Now.AddDays(5);
        var priceDropCommand = day1Command with
        {
            CurrentPriceAed = 2499.00m,
            CrawledAt = day5
        };

        var dropResult = await handler.HandleAsync(priceDropCommand, CancellationToken.None);

        dropResult.IsSuccess.ShouldBeTrue();
        dropResult.Value.PriceChanged.ShouldBeTrue();
        dropResult.Value.CurrentPriceAed.ShouldBe(2499.00m);

        repo.PricePeriods.Count.ShouldBe(2);

        var closedPeriod = repo.PricePeriods[0];
        closedPeriod.IsCurrent.ShouldBeFalse();
        closedPeriod.EndedAt.ShouldBe(day5);
        closedPeriod.PriceAed.ShouldBe(2899.00m);

        var newPeriod = repo.PricePeriods[1];
        newPeriod.IsCurrent.ShouldBeTrue();
        newPeriod.StartedAt.ShouldBe(day5);
        newPeriod.PriceAed.ShouldBe(2499.00m);
        newPeriod.PreviousPriceAed.ShouldBe(2899.00m);
        newPeriod.PriceChangePercent.ShouldBe(-13.80m);
    }

    [Fact]
    public async Task Rejects_non_utc_timestamp()
    {
        var repo = new FakeStoreListingRepository();
        var handler = new IngestStoreListingHandler(new IngestStoreListingValidator(), repo);
        var nonUtc = new DateTimeOffset(2026, 10, 4, 12, 0, 0, TimeSpan.FromHours(4));

        var command = new IngestStoreListingCommand(
            Guid.NewGuid(), "SKU", "https://url.com", "Title", null, 100m, null, true, null, false, null, nonUtc);

        var result = await handler.HandleAsync(command, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(Mercora.Domain.Common.ErrorCodes.Invalid);
    }

    [Fact]
    public async Task Unpriced_oos_new_listing_creates_null_price_oos_period()
    {
        var repo = new FakeStoreListingRepository();
        var handler = new IngestStoreListingHandler(new IngestStoreListingValidator(), repo);

        var command = new IngestStoreListingCommand(
            Guid.NewGuid(),
            "SKU-OOS-1",
            "https://amazon.ae/dp/OOS1",
            "Out of Stock Item",
            "Sony",
            CurrentPriceAed: null,
            OriginalPriceAed: 500m,
            InStock: true,
            SellerName: null,
            IsPrimeOrExpress: false,
            RawAttributesJson: "{\"is_first_party\":false}",
            CrawledAt: Now);

        var result = await handler.HandleAsync(command, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.CurrentPrice.ShouldBeNull();
        repo.PricePeriods.Count.ShouldBe(1);
        repo.PricePeriods[0].Price.ShouldBeNull();
        repo.PricePeriods[0].OriginalPrice.ShouldBeNull();
        repo.PricePeriods[0].InStock.ShouldBeFalse();
        repo.PricePeriods[0].PriceChanged.ShouldBeFalse();
        repo.PricePeriods[0].IsFirstParty.ShouldBe(false);
    }

    [Fact]
    public async Task Buy_box_seller_takeover_and_in_stock_null_seller_are_handled_accurately()
    {
        var repo = new FakeStoreListingRepository();
        var handler = new IngestStoreListingHandler(new IngestStoreListingValidator(), repo);
        var storeId = Guid.NewGuid();

        var initial = new IngestStoreListingCommand(
            storeId,
            "SKU-BB-1",
            "https://amazon.ae/dp/BB1",
            "Headphones",
            "Sony",
            CurrentPriceAed: 1000m,
            OriginalPriceAed: 1000m,
            InStock: true,
            SellerName: "Amazon.ae",
            IsPrimeOrExpress: true,
            RawAttributesJson: "{\"is_first_party\":true}",
            CrawledAt: Now);

        await handler.HandleAsync(initial, CancellationToken.None);
        repo.PricePeriods.Count.ShouldBe(1);
        repo.PricePeriods[0].OriginalPrice.ShouldBeNull();
        repo.PricePeriods[0].DiscountPercent.ShouldBeNull();
        repo.PricePeriods[0].IsFirstParty.ShouldBe(true);

        var nullSellerSibling = initial with
        {
            SellerName = null,
            RawAttributesJson = "{}",
            CrawledAt = Now.AddHours(1)
        };
        await handler.HandleAsync(nullSellerSibling, CancellationToken.None);
        repo.PricePeriods.Count.ShouldBe(1);
        repo.PricePeriods[0].LastConfirmedAt.ShouldBe(Now.AddHours(1));

        var takeover = initial with
        {
            SellerName = "3P Seller",
            RawAttributesJson = "{\"is_first_party\":false}",
            CrawledAt = Now.AddHours(2)
        };
        await handler.HandleAsync(takeover, CancellationToken.None);
        repo.PricePeriods.Count.ShouldBe(2);
        repo.PricePeriods[0].IsCurrent.ShouldBeFalse();
        repo.PricePeriods[1].SellerChanged.ShouldBeTrue();
        repo.PricePeriods[1].PriceChanged.ShouldBeFalse();
        repo.PricePeriods[1].PreviousSellerName.ShouldBe("Amazon.ae");
        repo.PricePeriods[1].SellerName.ShouldBe("3P Seller");
        repo.PricePeriods[1].IsFirstParty.ShouldBe(false);
        repo.PricePeriods[1].PriceChangePercent.ShouldBeNull();

        var oos = takeover with
        {
            CurrentPriceAed = null,
            OriginalPriceAed = null,
            InStock = false,
            SellerName = null,
            RawAttributesJson = "{}",
            CrawledAt = Now.AddHours(3)
        };
        await handler.HandleAsync(oos, CancellationToken.None);
        repo.PricePeriods.Count.ShouldBe(3);
        repo.PricePeriods[2].Price.ShouldBeNull();
        repo.PricePeriods[2].InStock.ShouldBeFalse();
        repo.PricePeriods[2].SellerName.ShouldBeNull();
        repo.PricePeriods[2].PreviousSellerName.ShouldBe("3P Seller");
        repo.PricePeriods[2].StockChanged.ShouldBeTrue();
        repo.PricePeriods[2].SellerChanged.ShouldBeTrue();
        repo.PricePeriods[2].PriceChanged.ShouldBeTrue();
    }
}
