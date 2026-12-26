using Mercora.Application.Catalog.GetCanonicalProduct;
using Mercora.Application.Tests.Fakes;
using Mercora.Domain.Entities;
using Shouldly;

namespace Mercora.Application.Tests.Catalog;

public class GetCanonicalProductByIdHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Cache_hit_returns_cached_response_without_querying_repository()
    {
        var canonicalRepo = new FakeCanonicalProductRepository();
        var cacheService = new FakeCacheService();
        var handler = new GetCanonicalProductByIdHandler(canonicalRepo, cacheService);

        var productId = Guid.NewGuid();
        var cachedResponse = new GetCanonicalProductByIdResponse(
            productId, "MERC-CACHED", "Cached Title", "Brand", null, null, null, null, "{}", 100m, 200m, []);

        await cacheService.SetAsync($"canonical_product:{productId}:AED", cachedResponse);

        var result = await handler.HandleAsync(new GetCanonicalProductByIdQuery(productId), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.MasterSku.ShouldBe("MERC-CACHED");
        canonicalRepo.SaveChangesCallCount.ShouldBe(0);
    }

    [Fact]
    public async Task Cache_miss_queries_repository_and_populates_cache()
    {
        var canonicalRepo = new FakeCanonicalProductRepository();
        var cacheService = new FakeCacheService();
        var handler = new GetCanonicalProductByIdHandler(canonicalRepo, cacheService);

        var product = CanonicalProduct.Create(
            "MERC-IPH-16", "iPhone 16", "Apple", "16", null, null, "Phones", "{}", Now).Value;
        canonicalRepo.Products.Add(product);

        var listing1 = StoreListing.Create(
            Guid.NewGuid(), "SKU-AMZ", "https://amazon.ae", "iPhone 16", "Apple", 3799m, 4000m, true, "Amazon", true, "{}", Now).Value;
        listing1.MatchTo(product.Id, 1.00m, Mercora.Domain.Enums.MatchAlgorithm.ExactBarcode, Now);

        var listing2 = StoreListing.Create(
            Guid.NewGuid(), "SKU-NOON", "https://noon.com", "iPhone 16", "Apple", 3699m, 4000m, true, "Noon", true, "{}", Now).Value;
        listing2.MatchTo(product.Id, 1.00m, Mercora.Domain.Enums.MatchAlgorithm.ExactBarcode, Now);

        canonicalRepo.Listings.Add(listing1);
        canonicalRepo.Listings.Add(listing2);

        var result = await handler.HandleAsync(new GetCanonicalProductByIdQuery(product.Id), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.MasterSku.ShouldBe("MERC-IPH-16");
        result.Value.LowestPriceAed.ShouldBe(3699m);
        result.Value.HighestPriceAed.ShouldBe(3799m);
        result.Value.Listings.Count.ShouldBe(2);

        cacheService.SetCallCount.ShouldBe(1);
    }

    [Fact]
    public async Task Returns_not_found_when_product_does_not_exist()
    {
        var canonicalRepo = new FakeCanonicalProductRepository();
        var cacheService = new FakeCacheService();
        var handler = new GetCanonicalProductByIdHandler(canonicalRepo, cacheService);

        var result = await handler.HandleAsync(new GetCanonicalProductByIdQuery(Guid.NewGuid()), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(Mercora.Domain.Common.ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Merged_product_redirects_to_active_target_and_filters_by_country()
    {
        var canonicalRepo = new FakeCanonicalProductRepository();
        var storeRepo = new FakeStoreRepository();
        var cacheService = new FakeCacheService();
        var handler = new GetCanonicalProductByIdHandler(canonicalRepo, cacheService, storeRepo);

        var target = CanonicalProduct.Create(
            "MERC-TARGET", "iPhone 16 Pro", "Apple", "16 Pro", null, null, "Phones", "{}", Now).Value;
        var merged = CanonicalProduct.Create(
            "MERC-MERGED", "iPhone 16 Pro Old", "Apple", "16 Pro", null, null, "Phones", "{}", Now).Value;
        merged.MarkMergedInto(target.Id, Now.AddMinutes(5));

        canonicalRepo.Products.Add(target);
        canonicalRepo.Products.Add(merged);

        var storeAe = Store.Create("Amazon", "www.amazon.ae", "AE", "AED", Now, crawlerKey: "amazon").Value;
        var storeSa = Store.Create("Carrefour", "www.carrefourksa.com", "SA", "SAR", Now, crawlerKey: "carrefour").Value;
        storeRepo.Stores.Add(storeAe);
        storeRepo.Stores.Add(storeSa);

        var listingAe = StoreListing.Create(
            storeAe.Id, "SKU-AE", "https://www.amazon.ae/dp/1", "iPhone 16 Pro", "Apple", 4500m, null, true, "Amazon.ae", true, "{}", Now, "AED").Value;
        listingAe.MatchTo(target.Id, 1m, Mercora.Domain.Enums.MatchAlgorithm.ExactBarcode, Now);

        var listingSa = StoreListing.Create(
            storeSa.Id, "SKU-SA", "https://www.carrefourksa.com/p/1", "iPhone 16 Pro", "Apple", 4000m, null, true, "Carrefour", false, "{}", Now, "SAR").Value;
        listingSa.MatchTo(target.Id, 1m, Mercora.Domain.Enums.MatchAlgorithm.ExactBarcode, Now);

        canonicalRepo.Listings.Add(listingAe);
        canonicalRepo.Listings.Add(listingSa);

        var allGcc = await handler.HandleAsync(new GetCanonicalProductByIdQuery(merged.Id, "AED"), CancellationToken.None);
        allGcc.IsSuccess.ShouldBeTrue();
        allGcc.Value.Id.ShouldBe(target.Id);
        allGcc.Value.Listings.Count.ShouldBe(2);
        allGcc.Value.Listings.Select(l => l.CountryCode).ShouldBe(["AE", "SA"], ignoreOrder: true);

        var uaeOnly = await handler.HandleAsync(new GetCanonicalProductByIdQuery(merged.Id, "AED", "AE"), CancellationToken.None);
        uaeOnly.IsSuccess.ShouldBeTrue();
        uaeOnly.Value.Id.ShouldBe(target.Id);
        uaeOnly.Value.Listings.Count.ShouldBe(1);
        uaeOnly.Value.Listings[0].CountryCode.ShouldBe("AE");
        uaeOnly.Value.LowestPriceAed.ShouldBe(4500m);
        uaeOnly.Value.HighestPriceAed.ShouldBe(4500m);
    }

    [Fact]
    public async Task Native_kwd_three_decimal_price_avoids_double_conversion_drift()
    {
        var canonicalRepo = new FakeCanonicalProductRepository();
        var storeRepo = new FakeStoreRepository();
        var cacheService = new FakeCacheService();
        var handler = new GetCanonicalProductByIdHandler(canonicalRepo, cacheService, storeRepo);

        var product = CanonicalProduct.Create(
            "MERC-KW-1", "Jarir KW Item", "HP", "Laptop", null, null, "Laptops", "{}", Now).Value;
        canonicalRepo.Products.Add(product);

        var kwStore = Store.Create("Jarir Bookstore", "www.jarir.com", "KW", "KWD", Now, crawlerKey: "jarir").Value;
        storeRepo.Stores.Add(kwStore);

        var kwListing = StoreListing.Create(
            kwStore.Id, "KW-1", "https://www.jarir.com/kw-en/p/1", "Jarir KW Item", "HP", 123.456m, 150.789m, true, "Jarir Bookstore", false, "{}", Now, "KWD").Value;
        kwListing.MatchTo(product.Id, 1m, Mercora.Domain.Enums.MatchAlgorithm.ExactBarcode, Now);
        canonicalRepo.Listings.Add(kwListing);

        var result = await handler.HandleAsync(new GetCanonicalProductByIdQuery(product.Id, "KWD", "KW"), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.LowestPrice.ShouldBe(123.456m);
        result.Value.HighestPrice.ShouldBe(123.456m);
        result.Value.Listings[0].CurrentPrice.ShouldBe(123.456m);
        result.Value.Listings[0].OriginalPrice.ShouldBe(150.789m);
    }
}
