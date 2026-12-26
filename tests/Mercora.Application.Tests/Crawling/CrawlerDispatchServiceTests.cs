using Mercora.Application.Abstractions;
using Mercora.Application.Crawling;
using Mercora.Application.Tests.Fakes;
using Mercora.Domain.Entities;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Mercora.Application.Tests.Crawling;

public class CrawlerDispatchServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task LoopA_dispatches_discovery_when_never_triggered_or_overdue_and_skips_recent()
    {
        var storeRepo = new FakeStoreRepository();
        var listingRepo = new FakeStoreListingRepository();
        var queue = new FakeCrawlerDispatchQueue();
        var options = Options.Create(new CrawlerSchedulerOptions
        {
            Enabled = true,
            RefreshBatchSizePerStore = 100,
            MaxPendingRefreshQueueDepth = 500
        });

        var neverTriggered = Store.Create("Amazon", "www.amazon.ae", "AE", "AED", Now, crawlerKey: "amazon").Value;
        var overdue = Store.Create("Noon", "www.noon.com", "AE", "AED", Now, crawlerKey: "noon").Value;
        overdue.MarkDiscoveryTriggered(Now.AddHours(-169));
        var recent = Store.Create("Jumbo", "jumbo.ae", "AE", "AED", Now, crawlerKey: "jumbo").Value;
        recent.MarkDiscoveryTriggered(Now.AddHours(-12));

        storeRepo.Stores.AddRange([neverTriggered, overdue, recent]);

        var service = new CrawlerDispatchService(storeRepo, listingRepo, queue, options, new FixedTimeProvider(Now));
        var result = await service.RunScheduledCycleAsync(CancellationToken.None);

        result.StoresEvaluated.ShouldBe(3);
        result.DiscoveryJobsDispatched.ShouldBe(2);
        queue.DiscoveryJobs.Select(j => j.CrawlerKey).ShouldBe(["amazon", "noon"], ignoreOrder: true);
        neverTriggered.LastDiscoveryTriggeredAt.ShouldBe(Now);
        overdue.LastDiscoveryTriggeredAt.ShouldBe(Now);
        recent.LastDiscoveryTriggeredAt.ShouldBe(Now.AddHours(-12));
    }

    [Fact]
    public async Task LoopB_dispatches_oldest_stale_listings_respects_inflight_and_backpressure()
    {
        var storeRepo = new FakeStoreRepository();
        var listingRepo = new FakeStoreListingRepository();
        var queue = new FakeCrawlerDispatchQueue();
        var options = Options.Create(new CrawlerSchedulerOptions
        {
            Enabled = true,
            RefreshBatchSizePerStore = 2,
            MaxPendingRefreshQueueDepth = 2
        });

        var store = Store.Create("Amazon", "www.amazon.ae", "AE", "AED", Now, crawlerKey: "amazon", refreshIntervalMinutes: 30).Value;
        store.MarkDiscoveryTriggered(Now);
        storeRepo.Stores.Add(store);

        var oldest = StoreListing.Create(store.Id, "SKU-OLDEST", "https://amazon.ae/1", "T1", "Apple", 100m, null, true, "Amazon.ae", true, "{}", Now.AddMinutes(-90)).Value;
        var midInFlight = StoreListing.Create(store.Id, "SKU-INFLIGHT", "https://amazon.ae/2", "T2", "Apple", 100m, null, true, "Amazon.ae", true, "{}", Now.AddMinutes(-60)).Value;
        var fresh = StoreListing.Create(store.Id, "SKU-FRESH", "https://amazon.ae/3", "T3", "Apple", 100m, null, true, "Amazon.ae", true, "{}", Now.AddMinutes(-10)).Value;

        listingRepo.Listings.AddRange([midInFlight, fresh, oldest]);
        queue.InFlightIds.Add(midInFlight.Id);

        var service = new CrawlerDispatchService(storeRepo, listingRepo, queue, options, new FixedTimeProvider(Now));
        var first = await service.RunScheduledCycleAsync(CancellationToken.None);

        first.RefreshJobsDispatched.ShouldBe(1);
        first.SkippedDueToBackpressure.ShouldBe(0);
        queue.RefreshJobs.Select(j => j.StoreSku).ShouldBe(["SKU-OLDEST"]);

        queue.RefreshDepthOverrides["amazon"] = 2;
        var second = await service.RunScheduledCycleAsync(CancellationToken.None);
        second.RefreshJobsDispatched.ShouldBe(0);
        second.SkippedDueToBackpressure.ShouldBe(1);
    }

    [Fact]
    public async Task Changing_store_refresh_interval_dynamically_changes_stale_qualification()
    {
        var storeRepo = new FakeStoreRepository();
        var listingRepo = new FakeStoreListingRepository();
        var queue = new FakeCrawlerDispatchQueue();
        var options = Options.Create(new CrawlerSchedulerOptions
        {
            Enabled = true,
            RefreshBatchSizePerStore = 10,
            MaxPendingRefreshQueueDepth = 100
        });

        var store = Store.Create("Noon", "www.noon.com", "AE", "AED", Now, crawlerKey: "noon", refreshIntervalMinutes: 60).Value;
        store.MarkDiscoveryTriggered(Now);
        storeRepo.Stores.Add(store);

        var listing = StoreListing.Create(store.Id, "SKU-45M", "https://noon.com/1", "Title", "Sony", 200m, null, true, "noon", true, "{}", Now.AddMinutes(-45)).Value;
        listingRepo.Listings.Add(listing);

        var service = new CrawlerDispatchService(storeRepo, listingRepo, queue, options, new FixedTimeProvider(Now));

        var at60 = await service.RunScheduledCycleAsync(CancellationToken.None);
        at60.RefreshJobsDispatched.ShouldBe(0);

        store.UpdateSchedule(168, 30, Now).IsSuccess.ShouldBeTrue();
        var at30 = await service.RunScheduledCycleAsync(CancellationToken.None);
        at30.RefreshJobsDispatched.ShouldBe(1);
        queue.RefreshJobs[0].StoreSku.ShouldBe("SKU-45M");
    }

    private sealed class FakeCrawlerDispatchQueue : ICrawlerDispatchQueue
    {
        public List<DiscoveryJobPayload> DiscoveryJobs { get; } = [];
        public List<RefreshJobPayload> RefreshJobs { get; } = [];
        public HashSet<Guid> InFlightIds { get; } = [];
        public Dictionary<string, long> RefreshDepthOverrides { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<bool> EnqueueDiscoveryJobAsync(DiscoveryJobPayload job, CancellationToken cancellationToken = default)
        {
            DiscoveryJobs.Add(job);
            return Task.FromResult(true);
        }

        public Task<int> EnqueueRefreshJobsAsync(string crawlerKey, IReadOnlyList<RefreshJobPayload> jobs, CancellationToken cancellationToken = default)
        {
            RefreshJobs.AddRange(jobs);
            return Task.FromResult(jobs.Count);
        }

        public Task<long> GetRefreshQueueDepthAsync(string crawlerKey, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(RefreshDepthOverrides.TryGetValue(crawlerKey, out var d) ? d : RefreshJobs.Count(j => j.CrawlerKey == crawlerKey));
        }

        public Task<long> GetDiscoveryQueueDepthAsync(string crawlerKey, CancellationToken cancellationToken = default)
            => Task.FromResult<long>(DiscoveryJobs.Count(j => j.CrawlerKey == crawlerKey));

        public Task<bool> TryMarkListingInFlightAsync(Guid listingId, TimeSpan ttl, CancellationToken cancellationToken = default)
            => Task.FromResult(InFlightIds.Add(listingId));

        public Task<IReadOnlyList<Guid>> FilterAndMarkInFlightAsync(IReadOnlyList<Guid> listingIds, TimeSpan ttl, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<Guid> accepted = listingIds.Where(id => InFlightIds.Add(id)).ToList();
            return Task.FromResult(accepted);
        }

        public Task<QueueStatusSnapshot> GetQueueStatusAsync(IReadOnlyCollection<string> crawlerKeys, int pendingMatchCount, int manualReviewCount, CancellationToken cancellationToken = default)
            => Task.FromResult(new QueueStatusSnapshot(0, 0, 0, new Dictionary<string, long>(), new Dictionary<string, long>(), pendingMatchCount, manualReviewCount, true));

        public Task<IReadOnlyList<DeadLetterItemDto>> PeekDeadLetterAsync(int maxCount = 50, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<DeadLetterItemDto>>([]);

        public Task<int> ReplayDeadLetterAsync(int maxCount = 50, CancellationToken cancellationToken = default)
            => Task.FromResult(0);
    }
}
