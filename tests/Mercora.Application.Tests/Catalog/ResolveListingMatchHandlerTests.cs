using Mercora.Application.Abstractions;
using Mercora.Application.Catalog.ResolveListingMatch;
using Mercora.Application.Tests.Fakes;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Shouldly;

namespace Mercora.Application.Tests.Catalog;

public class ResolveListingMatchHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);

    private static StoreListing CreateListing(string title = "iPhone 16 Pro", string brand = "Apple")
        => StoreListing.Create(
            Guid.NewGuid(),
            "SKU-1",
            "https://store.ae/p1",
            title,
            brand,
            4299m,
            null,
            true,
            "Apple Store",
            true,
            "{}",
            Now).Value;

    [Fact]
    public async Task Tier1_matches_exact_barcode_with_confidence_1()
    {
        var listingRepo = new FakeStoreListingRepository();
        var canonicalRepo = new FakeCanonicalProductRepository();
        var searchService = new FakeProductSearchService();
        var timeProvider = new FixedTimeProvider(Now);

        var canonical = CanonicalProduct.Create(
            "MERC-APL-IPH16P-128", "Apple iPhone 16 Pro 128GB", "Apple", "iPhone 16 Pro", "0195949826315", null, null, null, Now).Value;
        canonicalRepo.Products.Add(canonical);

        var listing = CreateListing();
        listingRepo.Listings.Add(listing);

        var handler = new ResolveListingMatchHandler(
            new ResolveListingMatchValidator(),
            listingRepo,
            canonicalRepo,
            searchService,
            timeProvider);

        var result = await handler.HandleAsync(
            new ResolveListingMatchCommand(listing.Id, EanOrUpc: "0195949826315"),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.CanonicalProductId.ShouldBe(canonical.Id);
        result.Value.MatchStatus.ShouldBe(MatchStatus.AutoMatched);
        result.Value.MatchConfidence.ShouldBe(1.000m);
        result.Value.MatchAlgorithm.ShouldBe(MatchAlgorithm.ExactBarcode);
        result.Value.CreatedNewCanonical.ShouldBeFalse();
    }

    [Fact]
    public async Task Tier2_matches_specs_fingerprint_with_confidence_098()
    {
        var listingRepo = new FakeStoreListingRepository();
        var canonicalRepo = new FakeCanonicalProductRepository();
        var searchService = new FakeProductSearchService();
        var timeProvider = new FixedTimeProvider(Now);

        var canonical = CanonicalProduct.Create(
            "MERC-SNY-WH1000XM5", "Sony WH-1000XM5 Wireless Headphones", "Sony", "WH-1000XM5", null, "WH1000XM5/B", null, null, Now).Value;
        canonicalRepo.Products.Add(canonical);

        var listing = CreateListing(title: "Sony Over-Ear ANC Headphones", brand: "Sony");
        listingRepo.Listings.Add(listing);

        var handler = new ResolveListingMatchHandler(
            new ResolveListingMatchValidator(),
            listingRepo,
            canonicalRepo,
            searchService,
            timeProvider);

        var result = await handler.HandleAsync(
            new ResolveListingMatchCommand(listing.Id, Model: "WH-1000XM5"),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.CanonicalProductId.ShouldBe(canonical.Id);
        result.Value.MatchStatus.ShouldBe(MatchStatus.AutoMatched);
        result.Value.MatchConfidence.ShouldBe(0.980m);
        result.Value.MatchAlgorithm.ShouldBe(MatchAlgorithm.SpecFingerprint);
        result.Value.CreatedNewCanonical.ShouldBeFalse();
    }

    [Fact]
    public async Task Tier3_auto_matches_candidate_with_score_above_85()
    {
        var listingRepo = new FakeStoreListingRepository();
        var canonicalRepo = new FakeCanonicalProductRepository();
        var searchService = new FakeProductSearchService();
        var timeProvider = new FixedTimeProvider(Now);

        var targetCanonicalId = Guid.NewGuid();
        searchService.CandidatesToReturn.Add(new ProductCandidate(
            targetCanonicalId, "MERC-DYS-V15", "Dyson V15 Detect", "Dyson", "V15", 0.920m));

        var listing = CreateListing("Dyson Cordless Vacuum Cleaner V15", "Dyson");
        listingRepo.Listings.Add(listing);

        var handler = new ResolveListingMatchHandler(
            new ResolveListingMatchValidator(),
            listingRepo,
            canonicalRepo,
            searchService,
            timeProvider);

        var result = await handler.HandleAsync(
            new ResolveListingMatchCommand(listing.Id),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.CanonicalProductId.ShouldBe(targetCanonicalId);
        result.Value.MatchStatus.ShouldBe(MatchStatus.AutoMatched);
        result.Value.MatchConfidence.ShouldBe(0.920m);
        result.Value.MatchAlgorithm.ShouldBe(MatchAlgorithm.AiEmbedding);
        result.Value.CreatedNewCanonical.ShouldBeFalse();
    }

    [Fact]
    public async Task Tier3_flags_candidate_for_manual_review_when_score_between_70_and_84()
    {
        var listingRepo = new FakeStoreListingRepository();
        var canonicalRepo = new FakeCanonicalProductRepository();
        var searchService = new FakeProductSearchService();
        var timeProvider = new FixedTimeProvider(Now);

        var targetCanonicalId = Guid.NewGuid();
        searchService.CandidatesToReturn.Add(new ProductCandidate(
            targetCanonicalId, "MERC-APL-AIRPODS", "Apple AirPods 3rd Gen", "Apple", "AirPods 3", 0.760m));

        var listing = CreateListing("Apple Earbuds Wireless Case", "Apple");
        listingRepo.Listings.Add(listing);

        var handler = new ResolveListingMatchHandler(
            new ResolveListingMatchValidator(),
            listingRepo,
            canonicalRepo,
            searchService,
            timeProvider);

        var result = await handler.HandleAsync(
            new ResolveListingMatchCommand(listing.Id),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.CanonicalProductId.ShouldBe(targetCanonicalId);
        result.Value.MatchStatus.ShouldBe(MatchStatus.ManualReview);
        result.Value.MatchConfidence.ShouldBe(0.760m);
        result.Value.MatchAlgorithm.ShouldBe(MatchAlgorithm.AiEmbedding);
        result.Value.CreatedNewCanonical.ShouldBeFalse();
    }

    [Fact]
    public async Task Tier3_creates_new_canonical_when_no_confident_match_found()
    {
        var listingRepo = new FakeStoreListingRepository();
        var canonicalRepo = new FakeCanonicalProductRepository();
        var searchService = new FakeProductSearchService();
        var timeProvider = new FixedTimeProvider(Now);

        searchService.CandidatesToReturn.Add(new ProductCandidate(
            Guid.NewGuid(), "MERC-OTH-999", "Completely Unrelated Product", "Other", null, 0.450m));

        var listing = CreateListing("Brand New Exotic Smartphone X1", "Exotic");
        listingRepo.Listings.Add(listing);

        var handler = new ResolveListingMatchHandler(
            new ResolveListingMatchValidator(),
            listingRepo,
            canonicalRepo,
            searchService,
            timeProvider);

        var result = await handler.HandleAsync(
            new ResolveListingMatchCommand(listing.Id),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.CreatedNewCanonical.ShouldBeTrue();
        result.Value.CanonicalProductId.ShouldNotBeNull();
        result.Value.MatchAlgorithm.ShouldBe(MatchAlgorithm.NewCanonical);
        canonicalRepo.Products.Count.ShouldBe(1);
        canonicalRepo.Products[0].Title.ShouldBe("Brand New Exotic Smartphone X1");
        canonicalRepo.Products[0].Brand.ShouldBe("Exotic");
    }

    [Fact]
    public async Task Tier1_matches_via_identifiers_table_and_respects_exclusions()
    {
        var listingRepo = new FakeStoreListingRepository();
        var canonicalRepo = new FakeCanonicalProductRepository();
        var searchService = new FakeProductSearchService();
        var timeProvider = new FixedTimeProvider(Now);

        var excludedCanonical = CanonicalProduct.Create(
            "MERC-EXCL-1", "Wrong Product", "Apple", "16", "0195949826315", null, null, "{}", Now).Value;
        var validCanonical = CanonicalProduct.Create(
            "MERC-VALID-2", "Right Product", "Apple", "16 Pro", null, null, null, "{}", Now).Value;

        canonicalRepo.Products.Add(excludedCanonical);
        canonicalRepo.Products.Add(validCanonical);
        canonicalRepo.Identifiers.Add(CanonicalProductIdentifier.Create(
            excludedCanonical.Id, ProductIdentifierType.Gtin, "0195949826315", "Apple", Now).Value);

        var listing = StoreListing.Create(
            Guid.NewGuid(),
            "SKU-EX",
            "https://store.ae/ex",
            "Unique Apple Item",
            "Apple",
            4999m,
            null,
            true,
            "Amazon.ae",
            true,
            "{\"gtin\":\"0195949826315\",\"stock_qty\":5,\"specs\":{\"storage\":\"512GB\"}}",
            Now).Value;
        listingRepo.Listings.Add(listing);

        canonicalRepo.Exclusions.Add(ListingMatchExclusion.Create(listing.Id, excludedCanonical.Id, "Mismatch", Now).Value);

        var handler = new ResolveListingMatchHandler(
            new ResolveListingMatchValidator(),
            listingRepo,
            canonicalRepo,
            searchService,
            timeProvider);

        var result = await handler.HandleAsync(new ResolveListingMatchCommand(listing.Id), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.CreatedNewCanonical.ShouldBeTrue();
        result.Value.MatchAlgorithm.ShouldBe(MatchAlgorithm.NewCanonical);
        var created = canonicalRepo.Products.Single(p => p.Id == result.Value.CanonicalProductId);
        created.Id.ShouldNotBe(excludedCanonical.Id);
        created.NormalizedSpecsJson.ShouldContain("512GB");
        created.NormalizedSpecsJson.ShouldNotContain("stock_qty");
    }

    [Fact]
    public async Task Tier2_skips_mpn_matching_when_brand_is_null_and_creates_unbranded_canonical()
    {
        var listingRepo = new FakeStoreListingRepository();
        var canonicalRepo = new FakeCanonicalProductRepository();
        var searchService = new FakeProductSearchService();
        var timeProvider = new FixedTimeProvider(Now);

        var branded = CanonicalProduct.Create(
            "MERC-BR-1", "Branded Adapter", "Anker", "A1", null, "MPN-123", null, "{}", Now).Value;
        canonicalRepo.Products.Add(branded);
        canonicalRepo.Identifiers.Add(CanonicalProductIdentifier.Create(
            branded.Id, ProductIdentifierType.Mpn, "MPN-123", "Anker", Now).Value);

        var unbrandedListing = StoreListing.Create(
            Guid.NewGuid(),
            "SKU-UNBR",
            "https://hypermax.com.om/p/1",
            "Power Adapter",
            null,
            12.500m,
            null,
            true,
            "HyperMax",
            false,
            "{\"mpn\":\"MPN-123\",\"object_id\":\"obj-1\",\"images\":[\"https://img.example/a.jpg\"]}",
            Now,
            currency: "OMR").Value;
        listingRepo.Listings.Add(unbrandedListing);

        var handler = new ResolveListingMatchHandler(
            new ResolveListingMatchValidator(),
            listingRepo,
            canonicalRepo,
            searchService,
            timeProvider);

        var result = await handler.HandleAsync(new ResolveListingMatchCommand(unbrandedListing.Id), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.CreatedNewCanonical.ShouldBeTrue();
        var created = canonicalRepo.Products.Single(p => p.Id == result.Value.CanonicalProductId);
        created.Brand.ShouldBeNull();
        created.Mpn.ShouldBe("MPN-123");
        created.NormalizedSpecsJson.ShouldContain("images");
        created.NormalizedSpecsJson.ShouldNotContain("object_id");
        canonicalRepo.Identifiers.Any(i => i.CanonicalProductId == created.Id && i.IdentifierType == ProductIdentifierType.Mpn).ShouldBeTrue();
    }
}
