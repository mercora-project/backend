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
}
