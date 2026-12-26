using FluentValidation;
using Mercora.Application.Abstractions;
using Mercora.Application.Catalog.ResolveListingMatch;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Mercora.Infrastructure.Persistence;
using Mercora.Infrastructure.Persistence.Repositories;
using Mercora.Infrastructure.Persistence.Seeding;
using Mercora.Integration.Tests.Fakes;
using Mercora.Worker;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Mercora.Integration.Tests.Ingestion;

public class ListingResolutionWorkerTests
{
    private const string ConnectionString = "Host=localhost;Database=mercora;Username=mercora;Password=mercora_dev_password;";
    private static readonly Guid AmazonAeStoreId = Guid.Parse("bd9ab965-f0e6-523c-8933-c0bc07eecd8d");

    [Fact]
    public async Task ProcessNextBatchAsync_drains_pending_listings_and_syncs_canonical_ids()
    {
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(ConnectionString));
        services.AddScoped<IStoreListingRepository, StoreListingRepository>();
        services.AddScoped<ICanonicalProductRepository, CanonicalProductRepository>();
        services.AddScoped<IProductSearchService, FakeProductSearchService>();
        services.AddSingleton<IValidator<ResolveListingMatchCommand>, ResolveListingMatchValidator>();
        services.AddScoped<ResolveListingMatchHandler>();
        var recordingIndex = new RecordingProductIndexService();
        services.AddSingleton<IProductIndexService>(recordingIndex);
        services.AddSingleton(TimeProvider.System);

        await using var sp = services.BuildServiceProvider();

        Guid listingId;
        await using (var setupScope = sp.CreateAsyncScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.MigrateAsync();
            await StoreSeeder.SeedAsync(db);

            var sku = $"TEST-RES-{Guid.NewGuid():N}";
            var listing = StoreListing.Create(
                AmazonAeStoreId,
                sku,
                $"https://www.amazon.ae/dp/{sku}",
                "Sony WH-1000XM5 Test Resolution",
                "Sony",
                1299m,
                null,
                true,
                "Amazon.ae",
                true,
                "{\"specs\":{\"color\":\"Black\"}}",
                DateTimeOffset.UtcNow,
                "AED").Value;

            db.StoreListings.Add(listing);
            await db.SaveChangesAsync();
            listingId = listing.Id;
        }

        var worker = new ListingResolutionWorker(
            sp.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,
            NullLogger<ListingResolutionWorker>.Instance);

        var processed = await worker.ProcessNextBatchAsync(CancellationToken.None);
        processed.ShouldBeGreaterThanOrEqualTo(1);

        await using (var verifyScope = sp.CreateAsyncScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var resolved = await db.StoreListings.AsNoTracking().FirstAsync(l => l.Id == listingId);
            resolved.MatchStatus.ShouldBe(MatchStatus.AutoMatched);
            resolved.CanonicalProductId.ShouldNotBeNull();
            recordingIndex.SyncedIds.ShouldContain(resolved.CanonicalProductId.Value);
        }
    }

    private sealed class RecordingProductIndexService : IProductIndexService
    {
        public List<Guid> SyncedIds { get; } = [];

        public Task EnsureIndexCreatedAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task IndexProductAsync(CanonicalProduct product, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task IndexProductsAsync(IEnumerable<CanonicalProduct> products, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DeleteProductAsync(Guid productId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SyncProductsByIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken = default)
        {
            SyncedIds.AddRange(productIds);
            return Task.CompletedTask;
        }
    }
}
