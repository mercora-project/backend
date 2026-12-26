using System.Data;
using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Mercora.Infrastructure.Persistence.Repositories;

public sealed class StoreListingRepository(AppDbContext dbContext) : IStoreListingRepository
{
    public Task<StoreListing?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.StoreListings.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public Task<StoreListing?> GetByStoreAndSkuAsync(Guid storeId, string storeSku, CancellationToken cancellationToken)
        => dbContext.StoreListings.FirstOrDefaultAsync(
            l => l.StoreId == storeId && l.StoreSku == storeSku,
            cancellationToken);

    public Task<ListingPricePeriod?> GetCurrentPricePeriodAsync(Guid storeListingId, CancellationToken cancellationToken)
        => dbContext.ListingPricePeriods.FirstOrDefaultAsync(
            p => p.StoreListingId == storeListingId && p.IsCurrent,
            cancellationToken);

    public async Task AddListingAsync(StoreListing listing, CancellationToken cancellationToken)
        => await dbContext.StoreListings.AddAsync(listing, cancellationToken);

    public async Task AddPricePeriodAsync(ListingPricePeriod pricePeriod, CancellationToken cancellationToken)
        => await dbContext.ListingPricePeriods.AddAsync(pricePeriod, cancellationToken);

    public async Task<IReadOnlyList<ListingPricePeriod>> GetPricePeriodsForCanonicalProductAsync(Guid canonicalProductId, CancellationToken cancellationToken)
        => await dbContext.ListingPricePeriods
            .AsNoTracking()
            .Join(
                dbContext.StoreListings.Where(l => l.CanonicalProductId == canonicalProductId),
                period => period.StoreListingId,
                listing => listing.Id,
                (period, listing) => period)
            .OrderBy(p => p.StartedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<StoreListing>> GetStaleListingsForStoreAsync(
        Guid storeId,
        DateTimeOffset staleBeforeUtc,
        int maxCount,
        CancellationToken cancellationToken)
    {
        if (maxCount <= 0)
        {
            return [];
        }

        return await dbContext.StoreListings
            .AsNoTracking()
            .Where(l => l.StoreId == storeId && l.LastCrawledAt <= staleBeforeUtc)
            .OrderBy(l => l.LastCrawledAt)
            .Take(maxCount)
            .ToListAsync(cancellationToken);
    }

    public async Task<(int PendingCount, int ManualReviewCount)> GetMatchStatusCountsAsync(CancellationToken cancellationToken)
    {
        var counts = await dbContext.StoreListings
            .AsNoTracking()
            .Where(l => l.MatchStatus == MatchStatus.Pending || l.MatchStatus == MatchStatus.ManualReview)
            .GroupBy(l => l.MatchStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var pending = counts.FirstOrDefault(c => c.Status == MatchStatus.Pending)?.Count ?? 0;
        var manualReview = counts.FirstOrDefault(c => c.Status == MatchStatus.ManualReview)?.Count ?? 0;

        return (pending, manualReview);
    }

    public async Task<IReadOnlyList<StoreListing>> GetListingsByMatchStatusAsync(
        MatchStatus status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var safePage = page < 1 ? 1 : page;
        var safeSize = pageSize is < 1 or > 100 ? 20 : pageSize;

        return await dbContext.StoreListings
            .AsNoTracking()
            .Where(l => l.MatchStatus == status)
            .OrderByDescending(l => l.LastCrawledAt)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, (int TotalListings, int StaleListings)>> GetListingHealthByStoreAsync(
        IReadOnlyDictionary<Guid, DateTimeOffset> staleCutoffsByStore,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, (int TotalListings, int StaleListings)>();
        var connection = dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;

        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var cmd = (NpgsqlCommand)connection.CreateCommand();
            if (staleCutoffsByStore.Count == 0)
            {
                cmd.CommandText = """
                    SELECT store_id, COUNT(*)::int AS total_listings, 0 AS stale_listings
                    FROM store_listings
                    GROUP BY store_id;
                    """;
            }
            else
            {
                var storeIds = staleCutoffsByStore.Keys.ToArray();
                var cutoffs = storeIds.Select(id => staleCutoffsByStore[id].ToUniversalTime()).ToArray();

                cmd.CommandText = """
                    SELECT
                        sl.store_id,
                        COUNT(*)::int AS total_listings,
                        COUNT(*) FILTER (WHERE c.cutoff IS NOT NULL AND sl.last_crawled_at <= c.cutoff)::int AS stale_listings
                    FROM store_listings sl
                    LEFT JOIN unnest(@store_ids::uuid[], @cutoffs::timestamptz[]) AS c(store_id, cutoff)
                        ON c.store_id = sl.store_id
                    GROUP BY sl.store_id;
                    """;

                cmd.Parameters.AddWithValue("store_ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, storeIds);
                cmd.Parameters.AddWithValue("cutoffs", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz, cutoffs);
            }

            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var storeId = reader.GetGuid(0);
                var total = reader.GetInt32(1);
                var stale = reader.GetInt32(2);
                result[storeId] = (total, stale);
            }
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }

        return result;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}
