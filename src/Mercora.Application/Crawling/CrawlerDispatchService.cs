using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Microsoft.Extensions.Options;

namespace Mercora.Application.Crawling;

public sealed class CrawlerDispatchService(
    IStoreRepository storeRepository,
    IStoreListingRepository storeListingRepository,
    ICrawlerDispatchQueue dispatchQueue,
    IOptions<CrawlerSchedulerOptions> options,
    TimeProvider timeProvider)
{
    public async Task<CrawlerDispatchCycleResult> RunScheduledCycleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var cfg = options.Value;
        var stores = await storeRepository.GetActiveTrackedAsync(cancellationToken);

        var discoveryDispatched = 0;
        var refreshDispatched = 0;
        var skippedBackpressure = 0;
        var dirty = false;

        foreach (var store in stores)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var discoveryDue = store.LastDiscoveryTriggeredAt is null ||
                               store.LastDiscoveryTriggeredAt.Value <= now - TimeSpan.FromHours(store.DiscoveryIntervalHours);

            if (discoveryDue)
            {
                var job = BuildDiscoveryJob(store, "scheduler", now);
                if (await dispatchQueue.EnqueueDiscoveryJobAsync(job, cancellationToken))
                {
                    store.MarkDiscoveryTriggered(now);
                    discoveryDispatched++;
                    dirty = true;
                }
            }

            var currentDepth = await dispatchQueue.GetRefreshQueueDepthAsync(store.CrawlerKey, cancellationToken);
            if (currentDepth >= cfg.MaxPendingRefreshQueueDepth)
            {
                skippedBackpressure++;
                continue;
            }

            var capacity = (int)Math.Min(cfg.RefreshBatchSizePerStore, cfg.MaxPendingRefreshQueueDepth - currentDepth);
            if (capacity <= 0)
            {
                skippedBackpressure++;
                continue;
            }

            var staleBefore = now - TimeSpan.FromMinutes(store.RefreshIntervalMinutes);
            var staleListings = await storeListingRepository.GetStaleListingsForStoreAsync(
                store.Id,
                staleBefore,
                capacity,
                cancellationToken);

            if (staleListings.Count == 0)
            {
                continue;
            }

            var inFlightTtl = TimeSpan.FromMinutes(store.RefreshIntervalMinutes);
            var allowedIds = (await dispatchQueue.FilterAndMarkInFlightAsync(
                staleListings.Select(l => l.Id).ToList(),
                inFlightTtl,
                cancellationToken)).ToHashSet();

            var jobs = staleListings
                .Where(l => allowedIds.Contains(l.Id))
                .Select(l => BuildRefreshJob(store, l, "scheduler", now))
                .ToList();

            if (jobs.Count > 0)
            {
                var pushed = await dispatchQueue.EnqueueRefreshJobsAsync(store.CrawlerKey, jobs, cancellationToken);
                if (pushed > 0)
                {
                    store.MarkRefreshDispatched(now);
                    refreshDispatched += pushed;
                    dirty = true;
                }
            }
        }

        if (dirty)
        {
            await storeRepository.SaveChangesAsync(cancellationToken);
        }

        return new CrawlerDispatchCycleResult(
            discoveryDispatched,
            refreshDispatched,
            stores.Count,
            skippedBackpressure);
    }

    public async Task<int> TriggerDiscoveryAsync(
        Guid? storeId,
        string? crawlerKey,
        string triggeredBy,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var stores = await LoadTargetStoresAsync(storeId, crawlerKey, cancellationToken);
        var dispatched = 0;

        foreach (var store in stores)
        {
            var job = BuildDiscoveryJob(store, triggeredBy, now);
            if (await dispatchQueue.EnqueueDiscoveryJobAsync(job, cancellationToken))
            {
                store.MarkDiscoveryTriggered(now);
                dispatched++;
            }
        }

        if (dispatched > 0)
        {
            await storeRepository.SaveChangesAsync(cancellationToken);
        }

        return dispatched;
    }

    public async Task<int> TriggerRefreshAsync(
        Guid? storeId,
        string? crawlerKey,
        int? maxItemsPerStore,
        bool forceIgnoreInterval,
        string triggeredBy,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var cfg = options.Value;
        var stores = await LoadTargetStoresAsync(storeId, crawlerKey, cancellationToken);
        var limit = maxItemsPerStore is > 0 ? maxItemsPerStore.Value : cfg.RefreshBatchSizePerStore;
        var dispatched = 0;

        foreach (var store in stores)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var staleBefore = forceIgnoreInterval
                ? now.AddMinutes(1)
                : now - TimeSpan.FromMinutes(store.RefreshIntervalMinutes);

            var staleListings = await storeListingRepository.GetStaleListingsForStoreAsync(
                store.Id,
                staleBefore,
                limit,
                cancellationToken);

            if (staleListings.Count == 0)
            {
                continue;
            }

            IReadOnlyList<StoreListing> selected;
            if (forceIgnoreInterval)
            {
                selected = staleListings;
            }
            else
            {
                var allowedIds = (await dispatchQueue.FilterAndMarkInFlightAsync(
                    staleListings.Select(l => l.Id).ToList(),
                    TimeSpan.FromMinutes(store.RefreshIntervalMinutes),
                    cancellationToken)).ToHashSet();

                selected = staleListings.Where(l => allowedIds.Contains(l.Id)).ToList();
            }

            var jobs = selected
                .Select(l => BuildRefreshJob(store, l, triggeredBy, now))
                .ToList();

            if (jobs.Count > 0)
            {
                var pushed = await dispatchQueue.EnqueueRefreshJobsAsync(store.CrawlerKey, jobs, cancellationToken);
                if (pushed > 0)
                {
                    store.MarkRefreshDispatched(now);
                    dispatched += pushed;
                }
            }
        }

        if (dispatched > 0)
        {
            await storeRepository.SaveChangesAsync(cancellationToken);
        }

        return dispatched;
    }

    private async Task<List<Store>> LoadTargetStoresAsync(
        Guid? storeId,
        string? crawlerKey,
        CancellationToken cancellationToken)
    {
        var stores = await storeRepository.GetActiveTrackedAsync(cancellationToken);

        IEnumerable<Store> filtered = stores;
        if (storeId.HasValue && storeId.Value != Guid.Empty)
        {
            filtered = filtered.Where(s => s.Id == storeId.Value);
        }

        if (!string.IsNullOrWhiteSpace(crawlerKey))
        {
            var normalized = crawlerKey.Trim();
            filtered = filtered.Where(s => string.Equals(s.CrawlerKey, normalized, StringComparison.OrdinalIgnoreCase));
        }

        return filtered.ToList();
    }

    private static DiscoveryJobPayload BuildDiscoveryJob(Store store, string triggeredBy, DateTimeOffset now)
        => new(
            Guid.NewGuid(),
            "discovery",
            store.Id,
            store.CrawlerKey,
            store.Name,
            store.Domain,
            store.CountryCode,
            store.Currency,
            triggeredBy,
            now);

    private static RefreshJobPayload BuildRefreshJob(Store store, StoreListing listing, string triggeredBy, DateTimeOffset now)
        => new(
            Guid.NewGuid(),
            "refresh",
            listing.Id,
            store.Id,
            store.CrawlerKey,
            listing.StoreSku,
            listing.Url,
            store.CountryCode,
            listing.Currency,
            listing.LastCrawledAt,
            triggeredBy,
            now);
}
