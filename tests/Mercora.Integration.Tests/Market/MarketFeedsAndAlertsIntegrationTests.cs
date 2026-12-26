using System.Text;
using System.Text.Json;
using Mercora.Application.Abstractions;
using Mercora.Application.Alerts;
using Mercora.Application.Exports;
using Mercora.Application.Market;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Mercora.Infrastructure.Alerts;
using Mercora.Infrastructure.Exports;
using Mercora.Infrastructure.Market;
using Mercora.Infrastructure.Persistence;
using Mercora.Infrastructure.Persistence.Repositories;
using Mercora.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Mercora.Integration.Tests.Market;

public class MarketFeedsAndAlertsIntegrationTests
{
    private const string ConnectionString = "Host=localhost;Database=mercora;Username=mercora;Password=mercora_dev_password;";
    private static readonly Guid AmazonAeStoreId = Guid.Parse("bd9ab965-f0e6-523c-8933-c0bc07eecd8d");
    private static readonly Guid CarrefourSaStoreId = Guid.Parse("d64487ae-26b8-543a-9f5a-257aea267c50");

    [Fact]
    public async Task Market_feeds_alerts_exports_and_store_health_work_end_to_end()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
        await StoreSeeder.SeedAsync(db);

        var now = DateTimeOffset.UtcNow;
        var org = Organization.Create($"TestOrg-{Guid.NewGuid():N}"[..24], "test@mercora.io", 1000, SubscriptionTier.Starter10K, now).Value;
        var canonical = CanonicalProduct.Create(
            $"MERC-MKT-{Guid.NewGuid():N}"[..24],
            "Sony WH-1000XM5 Market Test",
            "Sony",
            "WH-1000XM5",
            null,
            null,
            "Audio > Headphones",
            "{}",
            now).Value;

        var aeListing = StoreListing.Create(
            AmazonAeStoreId,
            $"MKT-AE-{Guid.NewGuid():N}"[..20],
            "https://www.amazon.ae/dp/MKT1",
            "Sony WH-1000XM5 Market Test",
            "Sony",
            1000m,
            1200m,
            true,
            "3P Seller",
            true,
            "{}",
            now.AddMinutes(-90),
            "AED").Value;
        aeListing.MatchTo(canonical.Id, 1m, MatchAlgorithm.ExactBarcode, now);

        var saListing = StoreListing.Create(
            CarrefourSaStoreId,
            $"MKT-SA-{Guid.NewGuid():N}"[..20],
            "https://www.carrefourksa.com/p/mkt1",
            "Sony WH-1000XM5 Market Test",
            "Sony",
            1500m,
            null,
            true,
            "Carrefour",
            false,
            "{}",
            now.AddMinutes(-5),
            "SAR").Value;
        saListing.MatchTo(canonical.Id, 1m, MatchAlgorithm.ExactBarcode, now);

        try
        {
            db.Organizations.Add(org);
            db.CanonicalProducts.Add(canonical);
            db.StoreListings.AddRange(aeListing, saListing);
            await db.SaveChangesAsync();

            var dropPeriod = ListingPricePeriod.StartNew(
                aeListing.Id,
                price: 1000m,
                originalPrice: 1200m,
                inStock: true,
                sellerName: "Amazon.ae",
                previousPrice: 1250m,
                startedAt: now.AddMinutes(-30),
                currency: "AED",
                priceChanged: true,
                isFirstParty: true).Value;

            var buyBoxLossPeriod = ListingPricePeriod.StartNew(
                aeListing.Id,
                price: 1000m,
                originalPrice: null,
                inStock: true,
                sellerName: "3P Seller",
                previousPrice: null,
                startedAt: now.AddMinutes(-10),
                currency: "AED",
                priceChanged: false,
                sellerChanged: true,
                isFirstParty: false,
                previousSellerName: "Amazon.ae").Value;

            dropPeriod.Close(now.AddMinutes(-10));
            var threePToThreeP = ListingPricePeriod.StartNew(
                aeListing.Id,
                price: 990m,
                originalPrice: null,
                inStock: true,
                sellerName: "3P Seller B",
                previousPrice: 1000m,
                startedAt: now.AddMinutes(-5),
                currency: "AED",
                priceChanged: true,
                sellerChanged: true,
                isFirstParty: false,
                previousSellerName: "3P Seller A").Value;
            buyBoxLossPeriod.Close(now.AddMinutes(-5));
            db.ListingPricePeriods.AddRange(dropPeriod, buyBoxLossPeriod, threePToThreeP);

            var buyBoxRule = AlertRule.Create(
                org.Id,
                "Amazon Buy Box Loss",
                AlertRuleType.BuyBoxLost,
                "https://example.com/hook",
                now,
                canonicalProductId: canonical.Id,
                monitoredSellerName: "Amazon.ae",
                webhookSecret: "sec").Value;

            db.AlertRules.Add(buyBoxRule);
            await db.SaveChangesAsync();

            var feedService = new PostgresMarketFeedService(db, TimeProvider.System);

            var buyBoxChanges = await feedService.GetMarketChangesAsync(
                new MarketChangesQuery(EventType: "buybox_change", Country: "AE", CanonicalProductId: canonical.Id, Since: now.AddHours(-2)));
            buyBoxChanges.Items.Count.ShouldBe(2);
            buyBoxChanges.Items[0].EventTypes.ShouldContain("buybox_change");

            var dropChanges = await feedService.GetMarketChangesAsync(
                new MarketChangesQuery(EventType: "price_drop", Country: "AE", CanonicalProductId: canonical.Id, Since: now.AddHours(-2)));
            dropChanges.Items.Count.ShouldBe(2);
            dropChanges.Items[0].EventTypes.ShouldContain("price_drop");

            var disparities = await feedService.GetPriceDisparityAsync(
                new PriceDisparityQuery(Brand: "Sony", Category: "Audio", MinStores: 2, Currency: "AED"));
            disparities.Items.Any(i => i.CanonicalProductId == canonical.Id).ShouldBeTrue();

            var losses = await feedService.GetBuyBoxLossesAsync(
                new BuyBoxLossesQuery(Seller: "Amazon.ae", Country: "AE", Brand: "Sony", Since: now.AddHours(-2)));
            losses.Items.Any(i => i.StoreListingId == aeListing.Id).ShouldBeTrue();

            var firstPartyLosses = await feedService.GetBuyBoxLossesAsync(
                new BuyBoxLossesQuery(FirstPartyLostOnly: true, Country: "AE", Brand: "Sony", Since: now.AddHours(-2)));
            firstPartyLosses.Items.Any(i => i.LostBySeller == "Amazon.ae" && i.WonBySeller == "3P Seller").ShouldBeTrue();
            firstPartyLosses.Items.Any(i => i.LostBySeller == "3P Seller A" && i.WonBySeller == "3P Seller B").ShouldBeFalse();

            var alertRepo = new AlertRepository(db);
            var fakeSender = new FakeWebhookSender { ResultToReturn = new WebhookSendResult(true, 200, null) };
            var alertService = new AlertProcessingService(alertRepo, fakeSender, TimeProvider.System);
            var ruleHandlers = new AlertRuleHandlers(alertRepo, fakeSender, TimeProvider.System);

            var eval1 = await alertService.EvaluatePendingPeriodsAsync(500);
            eval1.DeliveriesCreated.ShouldBeGreaterThanOrEqualTo(1);
            var eval2 = await alertService.EvaluatePendingPeriodsAsync(500);
            eval2.DeliveriesCreated.ShouldBe(0);

            buyBoxRule.SetActive(false, now);
            db.AlertRules.Update(buyBoxRule);
            await db.SaveChangesAsync();

            await alertService.DispatchDueDeliveriesAsync(100);
            var pausedDelivery = await db.AlertDeliveries.AsNoTracking().FirstAsync(d => d.AlertRuleId == buyBoxRule.Id);
            pausedDelivery.Status.ShouldBe(AlertDeliveryStatus.Pending);
            pausedDelivery.AttemptCount.ShouldBe(0);

            buyBoxRule.SetActive(true, now);
            db.AlertRules.Update(buyBoxRule);
            await db.SaveChangesAsync();

            var testPing = await ruleHandlers.TestRuleWebhookAsync(buyBoxRule.Id, org.Id, CancellationToken.None);
            testPing.IsSuccess.ShouldBeTrue();
            testPing.Value.Delivered.ShouldBeTrue();

            var dispatch = await alertService.DispatchDueDeliveriesAsync(100);
            dispatch.Delivered.ShouldBeGreaterThanOrEqualTo(1);

            var existingDelivery = await db.AlertDeliveries.FirstAsync(d => d.AlertRuleId == buyBoxRule.Id);
            existingDelivery.MarkFailed(500, "E1", now);
            existingDelivery.MarkFailed(500, "E2", now);
            existingDelivery.MarkFailed(500, "E3", now);
            existingDelivery.MarkFailed(500, "E4", now);
            existingDelivery.MarkFailed(500, "E5", now);
            await db.SaveChangesAsync();

            var retried = await ruleHandlers.RetryDeliveryAsync(existingDelivery.Id, org.Id, CancellationToken.None);
            retried.IsSuccess.ShouldBeTrue();
            retried.Value.Status.ShouldBe(AlertDeliveryStatus.Pending.ToString());
            retried.Value.AttemptCount.ShouldBe(0);

            var exportService = new PostgresDataExportService(db, TimeProvider.System);
            using var csvStream = new MemoryStream();
            await exportService.WriteCatalogExportAsync(new CatalogExportQuery(Format: "csv", Brand: "Sony", Country: "AE"), csvStream);
            var csvText = Encoding.UTF8.GetString(csvStream.ToArray());
            csvText.ShouldStartWith("canonical_product_id,master_sku,title");
            csvText.ShouldContain(aeListing.StoreSku);

            using var ndjsonStream = new MemoryStream();
            await exportService.WriteMarketChangesExportAsync(
                new MarketChangesExportQuery(Format: "ndjson", Since: now.AddHours(-2), Brand: "Sony", Country: "AE"),
                ndjsonStream);
            var ndjsonLines = Encoding.UTF8.GetString(ndjsonStream.ToArray())
                .Split('\n', StringSplitOptions.RemoveEmptyEntries);
            ndjsonLines.Length.ShouldBeGreaterThanOrEqualTo(1);
            JsonDocument.Parse(ndjsonLines[0]).RootElement.TryGetProperty("event_types", out _).ShouldBeTrue();

            var listingRepo = new StoreListingRepository(db);
            var cutoffs = new Dictionary<Guid, DateTimeOffset>
            {
                [AmazonAeStoreId] = now.AddMinutes(-30),
                [CarrefourSaStoreId] = now.AddMinutes(-30)
            };
            var health = await listingRepo.GetListingHealthByStoreAsync(cutoffs, CancellationToken.None);
            health[AmazonAeStoreId].StaleListings.ShouldBeGreaterThanOrEqualTo(1);
            health[CarrefourSaStoreId].TotalListings.ShouldBeGreaterThanOrEqualTo(1);
        }
        finally
        {
            var orgToRemove = await db.Organizations.FirstOrDefaultAsync(o => o.Id == org.Id);
            if (orgToRemove is not null)
            {
                db.Organizations.Remove(orgToRemove);
            }

            var listingsToRemove = await db.StoreListings
                .Where(l => l.Id == aeListing.Id || l.Id == saListing.Id)
                .ToListAsync();
            if (listingsToRemove.Count > 0)
            {
                db.StoreListings.RemoveRange(listingsToRemove);
            }

            var canonicalToRemove = await db.CanonicalProducts.FirstOrDefaultAsync(c => c.Id == canonical.Id);
            if (canonicalToRemove is not null)
            {
                db.CanonicalProducts.Remove(canonicalToRemove);
            }

            await db.SaveChangesAsync();
        }
    }

    private sealed class FakeWebhookSender : IWebhookSender
    {
        public WebhookSendResult ResultToReturn { get; set; } = new(true, 200, null);

        public Task<WebhookSendResult> SendAsync(
            string webhookUrl,
            string payloadJson,
            string eventType,
            Guid deliveryId,
            string? secret,
            CancellationToken cancellationToken)
            => Task.FromResult(ResultToReturn);
    }
}
