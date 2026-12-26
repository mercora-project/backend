using Mercora.Application.Ingestion;
using Mercora.Infrastructure.Ingestion;
using Mercora.Infrastructure.Persistence;
using Mercora.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace Mercora.Integration.Tests.Ingestion;

public class PostgresBulkListingIngestionServiceTests
{
    private const string ConnectionString = "Host=localhost;Database=mercora;Username=mercora;Password=mercora_dev_password;";
    private static readonly Guid AmazonAeStoreId = Guid.Parse("bd9ab965-f0e6-523c-8933-c0bc07eecd8d");
    private static readonly Guid JarirKwStoreId = Guid.Parse("1262b78e-4060-50b0-ac53-611d57920247");

    [Fact]
    public async Task Ingest_empty_batch_returns_zero_counts_immediately()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "Host=localhost;Database=mercora;"
            })
            .Build();

        var service = new PostgresBulkListingIngestionService(config);

        var result = await service.IngestBatchAsync([], CancellationToken.None);

        result.TotalProcessed.ShouldBe(0);
        result.NewListingsCreated.ShouldBe(0);
        result.ExistingListingsUpdated.ShouldBe(0);
        result.PricesConfirmed.ShouldBe(0);
        result.PricePeriodsOpened.ShouldBe(0);
        result.QuarantinedCount.ShouldBe(0);
        result.StaleSkippedCount.ShouldBe(0);
    }

    [Fact]
    public async Task IngestBatch_persists_attributes_quarantines_bad_rows_and_tracks_buybox_stock_scd2()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
        await StoreSeeder.SeedAsync(db);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = ConnectionString
            })
            .Build();

        var service = new PostgresBulkListingIngestionService(config);
        var sku = $"TEST-BB-{Guid.NewGuid():N}";
        var kwSku = $"TEST-KW-{Guid.NewGuid():N}";
        var baseTime = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.FromHours(4));
        var attrs = "{\"gtin\":\"0195949826315\",\"model_number\":\"MYWV3\",\"specs\":{\"storage\":\"256GB\"},\"images\":[\"https://img.example/1.jpg\"]}";

        var initialValid = new ScrapedListingRecord(
            AmazonAeStoreId,
            sku,
            "https://www.amazon.ae/dp/B0TEST1234",
            "Apple iPhone 16 Pro Max 256GB",
            "Apple",
            CurrentPrice: 5000m,
            OriginalPrice: 5000m,
            InStock: true,
            SellerName: "Amazon.ae",
            IsPrimeOrExpress: true,
            RawAttributesJson: attrs,
            CrawledAt: baseTime,
            Currency: "AED");

        var unknownStore = initialValid with
        {
            StoreId = Guid.NewGuid(),
            StoreSku = "BAD-STORE"
        };

        var firstResult = await service.IngestBatchAsync([initialValid, unknownStore], CancellationToken.None);
        firstResult.TotalProcessed.ShouldBe(2);
        firstResult.NewListingsCreated.ShouldBe(1);
        firstResult.PricePeriodsOpened.ShouldBe(1);
        firstResult.QuarantinedCount.ShouldBe(1);
        firstResult.QuarantinedRecords![0].Reason.ShouldBe("UnknownStoreId");

        var listing = await db.StoreListings.AsNoTracking().FirstAsync(l => l.StoreId == AmazonAeStoreId && l.StoreSku == sku);
        listing.RawAttributesJson.ShouldContain("0195949826315");
        listing.RawAttributesJson.ShouldContain("MYWV3");
        listing.RawAttributesJson.ShouldContain("256GB");
        listing.RawAttributesJson.ShouldContain("https://img.example/1.jpg");
        listing.OriginalPrice.ShouldBeNull();
        listing.LastCrawledAt.Offset.ShouldBe(TimeSpan.Zero);

        var p1 = await db.ListingPricePeriods.AsNoTracking().FirstAsync(p => p.StoreListingId == listing.Id && p.IsCurrent);
        p1.DiscountPercent.ShouldBeNull();
        p1.OriginalPrice.ShouldBeNull();
        p1.IsFirstParty.ShouldBe(true);
        p1.SellerName.ShouldBe("Amazon.ae");

        var staleRecord = initialValid with
        {
            CurrentPrice = 4000m,
            CrawledAt = baseTime.AddHours(-1)
        };
        var staleResult = await service.IngestBatchAsync([staleRecord], CancellationToken.None);
        staleResult.ExistingListingsUpdated.ShouldBe(0);
        staleResult.StaleSkippedCount.ShouldBe(1);

        var twisterNullSeller = initialValid with
        {
            SellerName = null,
            CrawledAt = baseTime.AddHours(1)
        };
        var confirmResult = await service.IngestBatchAsync([twisterNullSeller], CancellationToken.None);
        confirmResult.PricesConfirmed.ShouldBe(1);
        confirmResult.PricePeriodsOpened.ShouldBe(0);

        var afterConfirm = await db.ListingPricePeriods.AsNoTracking().FirstAsync(p => p.StoreListingId == listing.Id && p.IsCurrent);
        afterConfirm.SellerName.ShouldBe("Amazon.ae");

        var takeover = initialValid with
        {
            SellerName = "3P Seller",
            CrawledAt = baseTime.AddHours(2)
        };
        var takeoverResult = await service.IngestBatchAsync([takeover], CancellationToken.None);
        takeoverResult.PricePeriodsOpened.ShouldBe(1);

        var afterTakeover = await db.ListingPricePeriods.AsNoTracking().FirstAsync(p => p.StoreListingId == listing.Id && p.IsCurrent);
        afterTakeover.SellerChanged.ShouldBeTrue();
        afterTakeover.PriceChanged.ShouldBeFalse();
        afterTakeover.PreviousSellerName.ShouldBe("Amazon.ae");
        afterTakeover.SellerName.ShouldBe("3P Seller");
        afterTakeover.IsFirstParty.ShouldBe(false);
        afterTakeover.PriceChangePercent.ShouldBeNull();

        var oos = initialValid with
        {
            CurrentPrice = null,
            OriginalPrice = null,
            InStock = false,
            SellerName = null,
            CrawledAt = baseTime.AddHours(3)
        };
        var oosResult = await service.IngestBatchAsync([oos], CancellationToken.None);
        oosResult.PricePeriodsOpened.ShouldBe(1);

        var afterOos = await db.ListingPricePeriods.AsNoTracking().FirstAsync(p => p.StoreListingId == listing.Id && p.IsCurrent);
        afterOos.Price.ShouldBeNull();
        afterOos.InStock.ShouldBeFalse();
        afterOos.StockChanged.ShouldBeTrue();
        afterOos.SellerName.ShouldBeNull();

        var tinyPrice = new ScrapedListingRecord(
            JarirKwStoreId,
            kwSku,
            "https://www.jarir.com/kw-en/test",
            "Jarir KW Item",
            "HP",
            CurrentPrice: 0.010m,
            OriginalPrice: null,
            InStock: true,
            SellerName: "Jarir Bookstore",
            IsPrimeOrExpress: false,
            RawAttributesJson: "{}",
            CrawledAt: baseTime,
            Currency: "KWD");

        var hugeJump = tinyPrice with
        {
            CurrentPrice = 50000.123m,
            CrawledAt = baseTime.AddHours(1)
        };

        await service.IngestBatchAsync([tinyPrice], CancellationToken.None);
        await service.IngestBatchAsync([hugeJump], CancellationToken.None);

        var kwListing = await db.StoreListings.AsNoTracking().FirstAsync(l => l.StoreId == JarirKwStoreId && l.StoreSku == kwSku);
        kwListing.CurrentPrice.ShouldBe(50000.123m);

        var kwCurrent = await db.ListingPricePeriods.AsNoTracking().FirstAsync(p => p.StoreListingId == kwListing.Id && p.IsCurrent);
        kwCurrent.Price.ShouldBe(50000.123m);
        kwCurrent.PriceChangePercent.ShouldBe(999999.99m);
        kwCurrent.IsFirstParty.ShouldBe(true);
    }
}
