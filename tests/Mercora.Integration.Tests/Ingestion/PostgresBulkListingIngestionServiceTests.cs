using Mercora.Application.Ingestion;
using Mercora.Infrastructure.Ingestion;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace Mercora.Integration.Tests.Ingestion;

public class PostgresBulkListingIngestionServiceTests
{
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
    }

    [Fact]
    public async Task Throws_when_crawl_timestamp_is_not_utc()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "Host=localhost;Database=mercora;"
            })
            .Build();

        var service = new PostgresBulkListingIngestionService(config);

        var nonUtcRecord = new ScrapedListingRecord(
            Guid.NewGuid(),
            "SKU-OFFSET",
            "https://store.ae/p1",
            "Title",
            "Brand",
            100m,
            null,
            true,
            null,
            false,
            "{}",
            new DateTimeOffset(2026, 10, 7, 12, 0, 0, TimeSpan.FromHours(4)));

        await Should.ThrowAsync<ArgumentException>(() =>
            service.IngestBatchAsync([nonUtcRecord], CancellationToken.None));
    }

    [Fact]
    public async Task IngestBatch_persists_multi_currency_and_tracks_scd_type2()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "Host=localhost;Database=mercora;Username=mercora;Password=mercora_dev_password;"
            })
            .Build();

        var service = new PostgresBulkListingIngestionService(config);
        var noonStoreId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var sku = $"TEST-SAR-{Guid.NewGuid():N}";
        var now = DateTimeOffset.UtcNow;

        var initialRecord = new ScrapedListingRecord(
            noonStoreId,
            sku,
            "https://noon.com/saudi-en/test-product",
            "Apple iPhone 16 Pro Max 256GB Desert Titanium",
            "Apple",
            CurrentPrice: 5000m,
            OriginalPrice: 5500m,
            InStock: true,
            SellerName: "Noon KSA",
            IsPrimeOrExpress: true,
            RawAttributesJson: "{\"storage\":\"256GB\"}",
            CrawledAt: now,
            Currency: "SAR");

        var firstResult = await service.IngestBatchAsync([initialRecord], CancellationToken.None);

        firstResult.TotalProcessed.ShouldBe(1);
        firstResult.NewListingsCreated.ShouldBe(1);
        firstResult.PricePeriodsOpened.ShouldBe(1);

        var confirmRecord = initialRecord with { CrawledAt = now.AddHours(2) };
        var confirmResult = await service.IngestBatchAsync([confirmRecord], CancellationToken.None);

        confirmResult.TotalProcessed.ShouldBe(1);
        confirmResult.ExistingListingsUpdated.ShouldBe(1);
        confirmResult.PricesConfirmed.ShouldBe(1);
        confirmResult.PricePeriodsOpened.ShouldBe(0);

        var dropRecord = initialRecord with
        {
            CurrentPrice = 4750m,
            CrawledAt = now.AddHours(4)
        };
        var dropResult = await service.IngestBatchAsync([dropRecord], CancellationToken.None);

        dropResult.TotalProcessed.ShouldBe(1);
        dropResult.ExistingListingsUpdated.ShouldBe(1);
        dropResult.PricesConfirmed.ShouldBe(0);
        dropResult.PricePeriodsOpened.ShouldBe(1);
    }
}

