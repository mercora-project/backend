using Elastic.Clients.Elasticsearch;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Mercora.Infrastructure.Persistence;
using Mercora.Infrastructure.Persistence.Seeding;
using Mercora.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Mercora.Integration.Tests.Search;

public class ElasticsearchProductSearchServiceTests
{
    private const string ConnectionString = "Host=localhost;Database=mercora;Username=mercora;Password=mercora_dev_password;";
    private const string ElasticsearchUri = "http://localhost:9200";
    private static readonly Guid AmazonAeStoreId = Guid.Parse("bd9ab965-f0e6-523c-8933-c0bc07eecd8d");
    private static readonly Guid CarrefourSaStoreId = Guid.Parse("d64487ae-26b8-543a-9f5a-257aea267c50");

    [Fact]
    public async Task Index_sync_and_country_filtered_search_work_end_to_end()
    {
        var testIndex = $"mercora_test_{Guid.NewGuid():N}";
        var client = new ElasticsearchClient(new Uri(ElasticsearchUri));
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        await using var db = new AppDbContext(dbOptions);
        await db.Database.MigrateAsync();
        await StoreSeeder.SeedAsync(db);

        var esOptions = Options.Create(new ElasticsearchOptions
        {
            Uri = ElasticsearchUri,
            DefaultIndex = testIndex
        });

        var service = new ElasticsearchProductSearchService(
            esOptions,
            db,
            NullLogger<ElasticsearchProductSearchService>.Instance);

        var now = DateTimeOffset.UtcNow;
        var canonical = CanonicalProduct.Create(
            $"MERC-ES-{Guid.NewGuid():N}"[..24],
            "Apple iPhone 16 Pro Max Test",
            "Apple",
            "iPhone 16 Pro Max",
            null,
            null,
            "Electronics > Phones",
            "{}",
            now).Value;

        var aeListing = StoreListing.Create(
            AmazonAeStoreId,
            $"ES-AE-{Guid.NewGuid():N}"[..20],
            "https://www.amazon.ae/dp/ESTEST",
            "Apple iPhone 16 Pro Max Test",
            "Apple",
            4800m,
            null,
            true,
            "Amazon.ae",
            true,
            "{}",
            now,
            "AED").Value;
        aeListing.MatchTo(canonical.Id, 1m, MatchAlgorithm.ExactBarcode, now);

        var saListing = StoreListing.Create(
            CarrefourSaStoreId,
            $"ES-SA-{Guid.NewGuid():N}"[..20],
            "https://www.carrefourksa.com/p/estest",
            "Apple iPhone 16 Pro Max Test",
            "Apple",
            4500m,
            null,
            true,
            "Carrefour",
            false,
            "{}",
            now,
            "SAR").Value;
        saListing.MatchTo(canonical.Id, 1m, MatchAlgorithm.ExactBarcode, now);

        try
        {
            db.CanonicalProducts.Add(canonical);
            db.StoreListings.AddRange(aeListing, saListing);
            await db.SaveChangesAsync();

            await service.EnsureIndexCreatedAsync();
            await service.SyncProductsByIdsAsync([canonical.Id]);
            await client.Indices.RefreshAsync(testIndex);

            var allGcc = await service.SearchProductsAsync(
                query: "iPhone 16 Pro Max Test",
                brand: "apple",
                category: null,
                page: 1,
                pageSize: 10,
                currency: "AED",
                country: null);

            allGcc.Items.Count.ShouldBe(1);
            allGcc.Items[0].Id.ShouldBe(canonical.Id);
            allGcc.Items[0].StoreCount.ShouldBe(2);
            allGcc.Items[0].Countries.ShouldNotBeNull();
            allGcc.Items[0].Countries!.ShouldBe(["AE", "SA"], ignoreOrder: true);
            allGcc.Items[0].LowestPriceAed.ShouldBe(saListing.CurrentPriceAed);
            allGcc.Items[0].HighestPriceAed.ShouldBe(4800m);

            var saOnly = await service.SearchProductsAsync(
                query: "iPhone 16 Pro Max Test",
                brand: "apple",
                category: null,
                page: 1,
                pageSize: 10,
                currency: "AED",
                country: "SA");

            saOnly.Items.Count.ShouldBe(1);
            saOnly.Items[0].StoreCount.ShouldBe(1);
            saOnly.Items[0].Countries.ShouldBe(["SA"]);
            saOnly.Items[0].LowestPriceAed.ShouldBe(saListing.CurrentPriceAed);
            saOnly.Items[0].HighestPriceAed.ShouldBe(saListing.CurrentPriceAed);
        }
        finally
        {
            await client.Indices.DeleteAsync(testIndex);
            db.StoreListings.RemoveRange(aeListing, saListing);
            db.CanonicalProducts.Remove(canonical);
            await db.SaveChangesAsync();
        }
    }
}
