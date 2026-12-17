using Mercora.Api.Endpoints;
using Mercora.Application.Abstractions;
using Mercora.Application.Catalog.GetCanonicalProduct;
using Mercora.Application.Catalog.IngestStoreListing;
using Mercora.Application.Catalog.ResolveListingMatch;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Mercora.Integration.Tests.Fakes;
using Microsoft.AspNetCore.Http.HttpResults;
using Shouldly;

namespace Mercora.Integration.Tests.Endpoints;

public class CatalogEndpointsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Get_canonical_product_returns_200_when_found()
    {
        var canonicalRepo = new FakeCanonicalProductRepository();
        var cacheService = new FakeCacheService();
        var handler = new GetCanonicalProductByIdHandler(canonicalRepo, cacheService);

        var product = CanonicalProduct.Create(
            "MERC-SAM-S24U-256",
            "Samsung Galaxy S24 Ultra 256GB",
            "Samsung",
            "S24 Ultra",
            "8806095300000",
            "SM-S928B",
            "Electronics > Phones",
            "{}",
            Now).Value;
        canonicalRepo.Products.Add(product);

        var listing = StoreListing.Create(
            Guid.NewGuid(),
            "SKU-AMZ-S24",
            "https://amazon.ae/dp/B001",
            "Samsung Galaxy S24 Ultra",
            "Samsung",
            3799m,
            4999m,
            true,
            "Amazon.ae",
            true,
            "{}",
            Now).Value;
        listing.MatchTo(product.Id, 1.00m, MatchAlgorithm.ExactBarcode, Now);
        canonicalRepo.Listings.Add(listing);

        var result = await handler.HandleAsync(new GetCanonicalProductByIdQuery(product.Id), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Id.ShouldBe(product.Id);
        result.Value.MasterSku.ShouldBe("MERC-SAM-S24U-256");
        result.Value.LowestPriceAed.ShouldBe(3799m);
        result.Value.HighestPriceAed.ShouldBe(3799m);
        result.Value.Listings.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Get_canonical_product_returns_not_found_when_missing()
    {
        var canonicalRepo = new FakeCanonicalProductRepository();
        var cacheService = new FakeCacheService();
        var handler = new GetCanonicalProductByIdHandler(canonicalRepo, cacheService);

        var result = await handler.HandleAsync(new GetCanonicalProductByIdQuery(Guid.NewGuid()), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("not_found");
    }

    [Fact]
    public async Task Ingest_listing_returns_ok_on_valid_payload()
    {
        var storeListingRepo = new FakeStoreListingRepository();
        var validator = new IngestStoreListingValidator();
        var handler = new IngestStoreListingHandler(validator, storeListingRepo);

        var command = new IngestStoreListingCommand(
            Guid.NewGuid(),
            "SKU-NOON-999",
            "https://noon.com/p-999",
            "AirPods Pro 2nd Gen",
            "Apple",
            CurrentPriceAed: 799m,
            OriginalPriceAed: 949m,
            InStock: true,
            SellerName: "noon",
            IsPrimeOrExpress: true,
            RawAttributesJson: "{}",
            CrawledAt: Now);

        var result = await handler.HandleAsync(command, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.IsNewListing.ShouldBeTrue();
        result.Value.PriceChanged.ShouldBeTrue();
        result.Value.CurrentPriceAed.ShouldBe(799m);
    }

    [Fact]
    public async Task Ingest_listing_fails_on_negative_price()
    {
        var storeListingRepo = new FakeStoreListingRepository();
        var validator = new IngestStoreListingValidator();
        var handler = new IngestStoreListingHandler(validator, storeListingRepo);

        var command = new IngestStoreListingCommand(
            Guid.NewGuid(),
            "SKU-INVALID",
            "https://noon.com/p-inv",
            "Invalid Product",
            "Brand",
            CurrentPriceAed: -50m,
            OriginalPriceAed: null,
            InStock: true,
            SellerName: null,
            IsPrimeOrExpress: false,
            RawAttributesJson: "{}",
            CrawledAt: Now);

        var result = await handler.HandleAsync(command, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("invalid");
    }

    [Fact]
    public async Task Resolve_match_returns_auto_matched_for_barcode()
    {
        var listingRepo = new FakeStoreListingRepository();
        var canonicalRepo = new FakeCanonicalProductRepository();
        var searchService = new FakeProductSearchService();
        var timeProvider = TimeProvider.System;

        var canonical = CanonicalProduct.Create(
            "MERC-DYSON-V15",
            "Dyson V15 Detect Vacuum",
            "Dyson",
            "V15",
            "5025155050001",
            "368340-01",
            "Appliances > Vacuums",
            "{}",
            Now).Value;
        canonicalRepo.Products.Add(canonical);

        var listing = StoreListing.Create(
            Guid.NewGuid(),
            "SKU-DYS-1",
            "https://sharafdg.com/p-dys",
            "Dyson V15 Cordless Vacuum",
            "Dyson",
            2599m,
            2999m,
            true,
            "Sharaf DG",
            true,
            "{}",
            Now).Value;
        listingRepo.Listings.Add(listing);

        var handler = new ResolveListingMatchHandler(
            new ResolveListingMatchValidator(),
            listingRepo,
            canonicalRepo,
            searchService,
            timeProvider);

        var command = new ResolveListingMatchCommand(listing.Id, EanOrUpc: "5025155050001");
        var result = await handler.HandleAsync(command, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.MatchConfidence.ShouldBe(1.000m);
        result.Value.MatchStatus.ShouldBe(MatchStatus.AutoMatched);
        result.Value.CanonicalProductId.ShouldBe(canonical.Id);
    }

    [Fact]
    public async Task Resolve_match_fails_when_listing_not_found()
    {
        var listingRepo = new FakeStoreListingRepository();
        var canonicalRepo = new FakeCanonicalProductRepository();
        var searchService = new FakeProductSearchService();

        var handler = new ResolveListingMatchHandler(
            new ResolveListingMatchValidator(),
            listingRepo,
            canonicalRepo,
            searchService,
            TimeProvider.System);

        var command = new ResolveListingMatchCommand(Guid.NewGuid(), EanOrUpc: "1234567890123");
        var result = await handler.HandleAsync(command, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("not_found");
    }

    [Fact]
    public async Task Get_listing_by_id_returns_details_and_current_price_period()
    {
        var listingRepo = new FakeStoreListingRepository();

        var listing = StoreListing.Create(
            Guid.NewGuid(),
            "SKU-TEST-1",
            "https://store.ae/p1",
            "Test Title",
            "Test Brand",
            100m,
            120m,
            true,
            "Store Seller",
            true,
            "{}",
            Now).Value;
        listingRepo.Listings.Add(listing);

        var period = ListingPricePeriod.StartNew(
            listing.Id,
            100m,
            120m,
            true,
            "Store Seller",
            null,
            Now).Value;
        listingRepo.PricePeriods.Add(period);

        var foundListing = await listingRepo.GetByIdAsync(listing.Id, CancellationToken.None);
        var foundPeriod = await listingRepo.GetCurrentPricePeriodAsync(listing.Id, CancellationToken.None);

        foundListing.ShouldNotBeNull();
        foundListing.StoreSku.ShouldBe("SKU-TEST-1");
        foundPeriod.ShouldNotBeNull();
        foundPeriod.PriceAed.ShouldBe(100m);
        foundPeriod.DiscountPercent.ShouldBe(16.67m);
    }

    [Fact]
    public async Task Search_products_returns_matching_results()
    {
        var searchService = new FakeProductSearchService();
        var handler = new Mercora.Application.Catalog.SearchProducts.SearchProductsHandler(searchService);
        var canonicalId = Guid.NewGuid();

        searchService.SearchResultsToReturn.Add(new ProductSearchResult(
            canonicalId,
            "MERC-DYSON-AIRWRAP",
            "Dyson Airwrap Multi-Styler Complete Long",
            "Dyson",
            "Airwrap",
            "5025155067890",
            "400714-01",
            "Beauty > Hair",
            2199m,
            2399m,
            2));

        var query = new Mercora.Application.Catalog.SearchProducts.SearchProductsQuery("dyson", "Dyson", null, 1, 10);
        var result = await handler.HandleAsync(query, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.TotalCount.ShouldBe(1);
        result.Value.Items[0].Id.ShouldBe(canonicalId);
        result.Value.Items[0].Brand.ShouldBe("Dyson");
        result.Value.Items[0].LowestPriceAed.ShouldBe(2199m);
    }

    [Fact]
    public async Task Ingest_batch_enqueues_records_into_queue()
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var queueKey = $"mercora:test_batch_{Guid.NewGuid():N}";
        using var queue = new Mercora.Infrastructure.Ingestion.RedisListingIngestionQueue(
            config,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Mercora.Infrastructure.Ingestion.RedisListingIngestionQueue>.Instance,
            queueKey);

        var batch = new List<Mercora.Application.Ingestion.ScrapedListingRecord>
        {
            new(Guid.NewGuid(), "BATCH-1", "https://noon.com/b1", "Batch Item 1", "Brand", 150m, 180m, true, "Noon", true, "{}", Now),
            new(Guid.NewGuid(), "BATCH-2", "https://noon.com/b2", "Batch Item 2", "Brand", 250m, 280m, true, "Noon", false, "{}", Now)
        };

        await queue.EnqueueBatchAsync(batch, CancellationToken.None);
        var dequeued = await queue.DequeueBatchAsync(10, TimeSpan.FromSeconds(1), CancellationToken.None);

        dequeued.Count.ShouldBe(2);
        dequeued[0].StoreSku.ShouldBe("BATCH-1");
        dequeued[1].StoreSku.ShouldBe("BATCH-2");
    }
}
