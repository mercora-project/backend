using Mercora.Application.Catalog.GetProductPriceHistory;
using Mercora.Application.Tests.Fakes;
using Mercora.Domain.Entities;
using Shouldly;

namespace Mercora.Application.Tests.Catalog;

public class GetProductPriceHistoryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task HandleAsync_WhenProductNotFound_ReturnsNotFound()
    {
        var canonicalRepo = new FakeCanonicalProductRepository();
        var listingRepo = new FakeStoreListingRepository();
        var storeRepo = new FakeStoreRepository();
        var cacheService = new FakeCacheService();
        var handler = new GetProductPriceHistoryHandler(canonicalRepo, listingRepo, storeRepo, cacheService);

        var result = await handler.HandleAsync(new GetProductPriceHistoryQuery(Guid.NewGuid()), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(Mercora.Domain.Common.ErrorCodes.NotFound);
    }

    [Fact]
    public async Task HandleAsync_WithMultiStoreData_ReturnsAggregatedTimelineAndSummaries()
    {
        var canonicalRepo = new FakeCanonicalProductRepository();
        var listingRepo = new FakeStoreListingRepository();
        var storeRepo = new FakeStoreRepository();
        var cacheService = new FakeCacheService();
        var handler = new GetProductPriceHistoryHandler(canonicalRepo, listingRepo, storeRepo, cacheService);

        var product = CanonicalProduct.Create(
            "MERC-IPH-16", "iPhone 16", "Apple", "16", null, null, "Phones", "{}", Now).Value;
        canonicalRepo.Products.Add(product);

        var store1 = Store.Create("Amazon UAE", "amazon.ae", "AE", "AED", Now).Value;
        var store2 = Store.Create("Noon", "noon.com", "AE", "AED", Now).Value;
        storeRepo.Stores.Add(store1);
        storeRepo.Stores.Add(store2);

        var listing1 = StoreListing.Create(
            store1.Id, "SKU-AMZ-1", "https://amazon.ae/p/1", "iPhone 16", "Apple", 3799m, 4000m, true, "Amazon", true, "{}", Now).Value;
        listing1.MatchTo(product.Id, 1.00m, Mercora.Domain.Enums.MatchAlgorithm.ExactBarcode, Now);

        var listing2 = StoreListing.Create(
            store2.Id, "SKU-NOON-1", "https://noon.com/p/1", "iPhone 16", "Apple", 3699m, 4000m, true, "Noon", true, "{}", Now).Value;
        listing2.MatchTo(product.Id, 1.00m, Mercora.Domain.Enums.MatchAlgorithm.ExactBarcode, Now);

        canonicalRepo.Listings.Add(listing1);
        canonicalRepo.Listings.Add(listing2);
        listingRepo.Listings.Add(listing1);
        listingRepo.Listings.Add(listing2);

        var period1 = ListingPricePeriod.StartNew(listing1.Id, 3900m, 4000m, true, "Amazon", null, Now.AddDays(-2), "AED").Value;
        var period2 = ListingPricePeriod.StartNew(listing1.Id, 3799m, 4000m, true, "Amazon", 3900m, Now, "AED").Value;
        var period3 = ListingPricePeriod.StartNew(listing2.Id, 3699m, 4000m, true, "Noon", null, Now, "AED").Value;

        listingRepo.PricePeriods.Add(period1);
        listingRepo.PricePeriods.Add(period2);
        listingRepo.PricePeriods.Add(period3);

        var result = await handler.HandleAsync(new GetProductPriceHistoryQuery(product.Id, "AED"), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.CanonicalProductId.ShouldBe(product.Id);
        result.Value.Currency.ShouldBe("AED");
        result.Value.Stores.Count.ShouldBe(2);
        result.Value.Timeline.Count.ShouldBe(3);

        var amzSummary = result.Value.Stores.Single(s => s.StoreId == store1.Id);
        amzSummary.StoreName.ShouldBe("Amazon UAE");
        amzSummary.LowestPrice.ShouldBe(3799m);
        amzSummary.HighestPrice.ShouldBe(3900m);

        var noonSummary = result.Value.Stores.Single(s => s.StoreId == store2.Id);
        noonSummary.StoreName.ShouldBe("Noon");
        noonSummary.CurrentPrice.ShouldBe(3699m);
    }

    [Fact]
    public async Task HandleAsync_ResolvesMergedProductAndFiltersByCountry()
    {
        var canonicalRepo = new FakeCanonicalProductRepository();
        var listingRepo = new FakeStoreListingRepository();
        var storeRepo = new FakeStoreRepository();
        var cacheService = new FakeCacheService();
        var handler = new GetProductPriceHistoryHandler(canonicalRepo, listingRepo, storeRepo, cacheService);

        var target = CanonicalProduct.Create(
            "MERC-TARGET", "Galaxy S25", "Samsung", "S25", null, null, "Phones", "{}", Now).Value;
        var merged = CanonicalProduct.Create(
            "MERC-MERGED", "Galaxy S25 Dup", "Samsung", "S25", null, null, "Phones", "{}", Now).Value;
        merged.MarkMergedInto(target.Id, Now.AddMinutes(1));

        canonicalRepo.Products.Add(target);
        canonicalRepo.Products.Add(merged);

        var storeAe = Store.Create("Amazon", "www.amazon.ae", "AE", "AED", Now, crawlerKey: "amazon").Value;
        var storeSa = Store.Create("eXtra", "extra.com", "SA", "SAR", Now, crawlerKey: "extra").Value;
        storeRepo.Stores.Add(storeAe);
        storeRepo.Stores.Add(storeSa);

        var listingAe = StoreListing.Create(
            storeAe.Id, "SKU-AE-1", "https://www.amazon.ae/dp/2", "Galaxy S25", "Samsung", 3200m, null, true, "Amazon.ae", true, "{}", Now, "AED").Value;
        listingAe.MatchTo(target.Id, 1m, Mercora.Domain.Enums.MatchAlgorithm.ExactBarcode, Now);

        var listingSa = StoreListing.Create(
            storeSa.Id, "SKU-SA-1", "https://extra.com/p/2", "Galaxy S25", "Samsung", 3400m, null, true, "eXtra", false, "{}", Now, "SAR").Value;
        listingSa.MatchTo(target.Id, 1m, Mercora.Domain.Enums.MatchAlgorithm.ExactBarcode, Now);

        canonicalRepo.Listings.Add(listingAe);
        canonicalRepo.Listings.Add(listingSa);
        listingRepo.Listings.Add(listingAe);
        listingRepo.Listings.Add(listingSa);

        var pAe = ListingPricePeriod.StartNew(listingAe.Id, 3200m, null, true, "Amazon.ae", null, Now, "AED", isFirstParty: true, priceChanged: true).Value;
        var pSa = ListingPricePeriod.StartNew(listingSa.Id, 3400m, null, true, "eXtra", null, Now, "SAR", isFirstParty: true, priceChanged: true).Value;
        listingRepo.PricePeriods.Add(pAe);
        listingRepo.PricePeriods.Add(pSa);

        var result = await handler.HandleAsync(new GetProductPriceHistoryQuery(merged.Id, "AED", "AE"), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.CanonicalProductId.ShouldBe(target.Id);
        result.Value.Stores.Count.ShouldBe(1);
        result.Value.Stores[0].CountryCode.ShouldBe("AE");
        result.Value.Timeline.Count.ShouldBe(1);
        result.Value.Timeline[0].CountryCode.ShouldBe("AE");
        result.Value.Timeline[0].SellerName.ShouldBe("Amazon.ae");
        result.Value.Timeline[0].IsFirstParty.ShouldBe(true);
    }
}
