using Mercora.Application.Abstractions;
using Mercora.Application.Admin;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Mercora.Infrastructure.Persistence;
using Mercora.Infrastructure.Persistence.Repositories;
using Mercora.Infrastructure.Persistence.Seeding;
using Mercora.Infrastructure.Persistence.Services;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Mercora.Integration.Tests.Persistence;

public class CanonicalProductMergeServiceTests
{
    private const string ConnectionString = "Host=localhost;Database=mercora;Username=mercora;Password=mercora_dev_password;";
    private static readonly Guid AmazonAeStoreId = Guid.Parse("bd9ab965-f0e6-523c-8933-c0bc07eecd8d");

    [Fact]
    public async Task Merge_moves_listings_absorbs_unique_identifiers_and_writes_audit_row()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
        await StoreSeeder.SeedAsync(db);

        var now = DateTimeOffset.UtcNow;
        var source = CanonicalProduct.Create($"MERC-SRC-{Guid.NewGuid():N}"[..24], "Source Title", "Sony", "XM5", null, "DUP-MPN", null, "{}", now).Value;
        var target = CanonicalProduct.Create($"MERC-TGT-{Guid.NewGuid():N}"[..24], "Target Title", "Sony", "XM5", null, "DUP-MPN", null, "{}", now).Value;

        var listing = StoreListing.Create(
            AmazonAeStoreId,
            $"MRG-SKU-{Guid.NewGuid():N}"[..20],
            "https://www.amazon.ae/dp/MRG",
            "Source Listing",
            "Sony",
            1100m,
            null,
            true,
            "Amazon.ae",
            true,
            "{}",
            now,
            "AED").Value;
        listing.MatchTo(source.Id, 1m, MatchAlgorithm.ExactBarcode, now);

        var uniqueMpn = CanonicalProductIdentifier.Create(source.Id, ProductIdentifierType.Mpn, $"UNQ-{Guid.NewGuid():N}"[..16], "Sony", now).Value;
        var dupSrcMpn = CanonicalProductIdentifier.Create(source.Id, ProductIdentifierType.Mpn, "DUP-MPN", "Sony", now).Value;
        var dupTgtMpn = CanonicalProductIdentifier.Create(target.Id, ProductIdentifierType.Mpn, "DUP-MPN", "Sony", now).Value;

        db.CanonicalProducts.AddRange(source, target);
        db.StoreListings.Add(listing);
        db.CanonicalProductIdentifiers.AddRange(uniqueMpn, dupSrcMpn, dupTgtMpn);
        await db.SaveChangesAsync();

        var mergeService = new CanonicalProductMergeService(db);
        var indexRecorder = new RecordingIndexService();
        var mergeHandler = new MergeCanonicalProductsHandler(mergeService, indexRecorder, TimeProvider.System);

        var mergeResult = await mergeHandler.HandleAsync(
            new MergeCanonicalProductsCommand(source.Id, target.Id, "Duplicate SKU", "admin-test"),
            CancellationToken.None);

        mergeResult.IsSuccess.ShouldBeTrue();
        mergeResult.Value.MovedListingsCount.ShouldBe(1);
        mergeResult.Value.AbsorbedIdentifiersCount.ShouldBe(1);
        indexRecorder.SyncedBatches.Any(b => b.Contains(source.Id) && b.Contains(target.Id)).ShouldBeTrue();

        var reloadedSource = await db.CanonicalProducts.AsNoTracking().FirstAsync(p => p.Id == source.Id);
        reloadedSource.Status.ShouldBe(CanonicalProductStatus.Merged);
        reloadedSource.MergedIntoId.ShouldBe(target.Id);

        var reloadedListing = await db.StoreListings.AsNoTracking().FirstAsync(l => l.Id == listing.Id);
        reloadedListing.CanonicalProductId.ShouldBe(target.Id);

        var mergeAudit = await db.CanonicalProductMerges.AsNoTracking().FirstOrDefaultAsync(m => m.Id == mergeResult.Value.MergeId);
        mergeAudit.ShouldNotBeNull();
        mergeAudit.MergedBy.ShouldBe("admin-test");

        var excludeHandler = new ExcludeListingMatchHandler(
            new StoreListingRepository(db),
            mergeService,
            indexRecorder,
            TimeProvider.System);

        var excludeResult = await excludeHandler.HandleAsync(
            new ExcludeListingMatchCommand(listing.Id, target.Id, "Wrong match"),
            CancellationToken.None);

        excludeResult.IsSuccess.ShouldBeTrue();
        excludeResult.Value.UnmatchedFromExcluded.ShouldBeTrue();
        excludeResult.Value.MatchStatus.ShouldBe(MatchStatus.Pending.ToString());

        var afterExclude = await db.StoreListings.AsNoTracking().FirstAsync(l => l.Id == listing.Id);
        afterExclude.CanonicalProductId.ShouldBeNull();
        afterExclude.MatchStatus.ShouldBe(MatchStatus.Pending);

        var exclusionExists = await db.ListingMatchExclusions.AsNoTracking()
            .AnyAsync(e => e.StoreListingId == listing.Id && e.CanonicalProductId == target.Id);
        exclusionExists.ShouldBeTrue();
    }

    private sealed class RecordingIndexService : IProductIndexService
    {
        public List<IReadOnlyCollection<Guid>> SyncedBatches { get; } = [];

        public Task EnsureIndexCreatedAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task IndexProductAsync(CanonicalProduct product, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task IndexProductsAsync(IEnumerable<CanonicalProduct> products, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DeleteProductAsync(Guid productId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SyncProductsByIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken = default)
        {
            SyncedBatches.Add(productIds);
            return Task.CompletedTask;
        }
    }
}
