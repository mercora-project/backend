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
        canonicalRepo.Products.Count.ShouldBe(1);
        canonicalRepo.Products[0].Title.ShouldBe("Brand New Exotic Smartphone X1");
        canonicalRepo.Products[0].Brand.ShouldBe("Exotic");
    }
}
