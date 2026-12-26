using System.Text.Json;
using Mercora.Application.Crawling;
using Mercora.Infrastructure.Crawling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using StackExchange.Redis;

namespace Mercora.Integration.Tests.Crawling;

public class RedisCrawlerDispatchQueueTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Enqueues_snake_case_jobs_dedups_inflight_and_replays_dlq()
    {
        var prefix = $"mercora_test_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().Build();
        using var queue = new RedisCrawlerDispatchQueue(config, NullLogger<RedisCrawlerDispatchQueue>.Instance, prefix);

        using var mux = await ConnectionMultiplexer.ConnectAsync("localhost:6379,abortConnect=false,connectTimeout=1500");
        mux.IsConnected.ShouldBeTrue("Redis must be reachable for crawler dispatch queue integration test.");
        var db = mux.GetDatabase();

        var discoveryJob = new DiscoveryJobPayload(
            Guid.NewGuid(),
            "discovery",
            Guid.NewGuid(),
            "carrefour",
            "Carrefour",
            "www.carrefouruae.com",
            "AE",
            "AED",
            "admin",
            Now);

        await queue.EnqueueDiscoveryJobAsync(discoveryJob);
        (await queue.GetDiscoveryQueueDepthAsync("carrefour")).ShouldBe(1);

        var rawDiscovery = await db.ListRangeAsync($"{prefix}:crawl:discovery:carrefour", 0, 0);
        rawDiscovery.Length.ShouldBe(1);
        rawDiscovery[0].ToString().ShouldContain("\"crawler_key\":\"carrefour\"");
        rawDiscovery[0].ToString().ShouldContain("\"country_code\":\"AE\"");

        var listingId = Guid.NewGuid();
        var refreshJob = new RefreshJobPayload(
            Guid.NewGuid(),
            "refresh",
            listingId,
            discoveryJob.StoreId,
            "carrefour",
            "765284",
            "https://www.carrefouruae.com/mafuae/en/p/765284",
            "AE",
            "AED",
            Now.AddHours(-2),
            "scheduler",
            Now);

        await queue.EnqueueRefreshJobsAsync("carrefour", [refreshJob]);
        (await queue.GetRefreshQueueDepthAsync("carrefour")).ShouldBe(1);

        var firstFilter = await queue.FilterAndMarkInFlightAsync([listingId], TimeSpan.FromMinutes(10));
        firstFilter.ShouldBe([listingId]);
        var secondFilter = await queue.FilterAndMarkInFlightAsync([listingId], TimeSpan.FromMinutes(10));
        secondFilter.ShouldBeEmpty();

        var dlqEnvelope = JsonSerializer.Serialize(new
        {
            reason = "UnknownStoreId",
            failed_at = Now,
            raw_payload = "{\"StoreSku\":\"REPLAY-1\"}"
        });
        await db.ListRightPushAsync($"{prefix}:scraped_listings_dlq", dlqEnvelope);

        var peeked = await queue.PeekDeadLetterAsync(10);
        peeked.Count.ShouldBe(1);
        peeked[0].Reason.ShouldBe("UnknownStoreId");
        peeked[0].RawPayload.ShouldBe("{\"StoreSku\":\"REPLAY-1\"}");

        var replayed = await queue.ReplayDeadLetterAsync(10);
        replayed.ShouldBe(1);
        (await db.ListLengthAsync($"{prefix}:scraped_listings_dlq")).ShouldBe(0);
        (await db.ListLeftPopAsync($"{prefix}:scraped_listings_queue")).ToString().ShouldBe("{\"StoreSku\":\"REPLAY-1\"}");
    }
}
