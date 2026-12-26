using System.Text.Json;
using Mercora.Application.Ingestion;
using Mercora.Infrastructure.Ingestion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using StackExchange.Redis;

namespace Mercora.Integration.Tests.Ingestion;

public class ListingIngestionQueueTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Enqueues_and_dequeues_batch_successfully()
    {
        var config = new ConfigurationBuilder().Build();
        var queueKey = $"mercora:test_q1_{Guid.NewGuid():N}";
        using var queue = new RedisListingIngestionQueue(config, NullLogger<RedisListingIngestionQueue>.Instance, queueKey);

        var records = new List<ScrapedListingRecord>
        {
            new(Guid.NewGuid(), "SKU-Q-1", "https://amazon.ae/p1", "Product 1", "Brand A", 100m, 120m, true, "Seller A", true, "{}", Now),
            new(Guid.NewGuid(), "SKU-Q-2", "https://amazon.ae/p2", "Product 2", "Brand B", 200m, 250m, true, "Seller B", false, "{}", Now)
        };

        await queue.EnqueueBatchAsync(records, CancellationToken.None);

        var dequeued = await queue.DequeueBatchAsync(10, TimeSpan.FromSeconds(1), CancellationToken.None);

        dequeued.Count.ShouldBe(2);
        dequeued[0].StoreSku.ShouldBe("SKU-Q-1");
        dequeued[1].StoreSku.ShouldBe("SKU-Q-2");
    }

    [Fact]
    public async Task Dequeues_up_to_requested_batch_size()
    {
        var config = new ConfigurationBuilder().Build();
        var queueKey = $"mercora:test_q2_{Guid.NewGuid():N}";
        using var queue = new RedisListingIngestionQueue(config, NullLogger<RedisListingIngestionQueue>.Instance, queueKey);

        var records = Enumerable.Range(1, 5).Select(i =>
            new ScrapedListingRecord(Guid.NewGuid(), $"SKU-BATCH-{i}", $"https://noon.com/p{i}", $"Product {i}", "Brand", 50m * i, null, true, null, false, "{}", Now)
        ).ToList();

        await queue.EnqueueBatchAsync(records, CancellationToken.None);

        var firstBatch = await queue.DequeueBatchAsync(3, TimeSpan.FromSeconds(1), CancellationToken.None);
        firstBatch.Count.ShouldBe(3);

        var secondBatch = await queue.DequeueBatchAsync(3, TimeSpan.FromSeconds(1), CancellationToken.None);
        secondBatch.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Malformed_json_goes_to_dlq_while_valid_records_dequeue()
    {
        var queueKey = $"mercora:test_dlq_{Guid.NewGuid():N}";
        var processingKey = $"{queueKey}:processing";
        var dlqKey = $"{queueKey}:dlq";
        var config = new ConfigurationBuilder().Build();
        using var queue = new RedisListingIngestionQueue(config, NullLogger<RedisListingIngestionQueue>.Instance, queueKey);

        using var mux = await ConnectionMultiplexer.ConnectAsync("localhost:6379,abortConnect=false,connectTimeout=1500");
        mux.IsConnected.ShouldBeTrue("Redis must be reachable for DLQ integration test.");
        var db = mux.GetDatabase();

        var validRecord = new ScrapedListingRecord(
            Guid.NewGuid(), "SKU-VALID-1", "https://amazon.ae/p1", "Valid Product", "Sony",
            199m, 249m, true, "Amazon.ae", true, "{}", Now);
        var validJson = JsonSerializer.Serialize(validRecord);

        await db.ListRightPushAsync(queueKey, ["{not-valid-json", validJson]);

        var lease = await queue.DequeueLeaseAsync(10, TimeSpan.FromSeconds(1), CancellationToken.None);
        lease.FromRedis.ShouldBeTrue();
        lease.RawItemCount.ShouldBe(2);
        lease.Records.Count.ShouldBe(1);
        lease.Records[0].StoreSku.ShouldBe("SKU-VALID-1");

        await queue.AcknowledgeLeaseAsync(lease, CancellationToken.None);
        (await db.ListLengthAsync(processingKey)).ShouldBe(0);
        (await db.ListLengthAsync(dlqKey)).ShouldBe(1);

        var dlqEntry = await db.ListLeftPopAsync(dlqKey);
        dlqEntry.ToString().ShouldContain("{not-valid-json");
        dlqEntry.ToString().ShouldContain("JsonException");
    }

    [Fact]
    public async Task RecoverProcessingQueueAsync_restores_unacked_items_in_fifo_order()
    {
        var queueKey = $"mercora:test_rec_{Guid.NewGuid():N}";
        var processingKey = $"{queueKey}:processing";
        var config = new ConfigurationBuilder().Build();
        using var queue = new RedisListingIngestionQueue(config, NullLogger<RedisListingIngestionQueue>.Instance, queueKey);

        using var mux = await ConnectionMultiplexer.ConnectAsync("localhost:6379,abortConnect=false,connectTimeout=1500");
        mux.IsConnected.ShouldBeTrue("Redis must be reachable for recovery integration test.");
        var db = mux.GetDatabase();

        var r1 = new ScrapedListingRecord(Guid.NewGuid(), "SKU-REC-1", "https://amazon.ae/1", "P1", "Sony", 100m, null, true, "Amazon.ae", true, "{}", Now);
        var r2 = new ScrapedListingRecord(Guid.NewGuid(), "SKU-REC-2", "https://amazon.ae/2", "P2", "Sony", 200m, null, true, "Amazon.ae", true, "{}", Now);

        await queue.EnqueueBatchAsync([r1, r2], CancellationToken.None);
        var lease = await queue.DequeueLeaseAsync(2, TimeSpan.FromSeconds(1), CancellationToken.None);
        lease.Records.Count.ShouldBe(2);
        (await db.ListLengthAsync(processingKey)).ShouldBe(2);
        (await db.ListLengthAsync(queueKey)).ShouldBe(0);

        var recovered = await queue.RecoverProcessingQueueAsync(CancellationToken.None);
        recovered.ShouldBe(2);
        (await db.ListLengthAsync(processingKey)).ShouldBe(0);

        var secondLease = await queue.DequeueLeaseAsync(2, TimeSpan.FromSeconds(1), CancellationToken.None);
        secondLease.Records.Select(r => r.StoreSku).ShouldBe(["SKU-REC-1", "SKU-REC-2"]);
        await queue.AcknowledgeLeaseAsync(secondLease, CancellationToken.None);
    }

    [Fact]
    public async Task RequeueLeaseAsync_returns_items_to_main_queue()
    {
        var queueKey = $"mercora:test_rq_{Guid.NewGuid():N}";
        var config = new ConfigurationBuilder().Build();
        using var queue = new RedisListingIngestionQueue(config, NullLogger<RedisListingIngestionQueue>.Instance, queueKey);

        var r1 = new ScrapedListingRecord(Guid.NewGuid(), "SKU-RQ-1", "https://noon.com/1", "P1", "Apple", 300m, null, true, "noon", true, "{}", Now);
        var r2 = new ScrapedListingRecord(Guid.NewGuid(), "SKU-RQ-2", "https://noon.com/2", "P2", "Apple", 400m, null, true, "noon", true, "{}", Now);

        await queue.EnqueueBatchAsync([r1, r2], CancellationToken.None);

        var firstLease = await queue.DequeueLeaseAsync(2, TimeSpan.FromSeconds(1), CancellationToken.None);
        firstLease.Records.Count.ShouldBe(2);

        await queue.RequeueLeaseAsync(firstLease, CancellationToken.None);

        var replayed = await queue.DequeueLeaseAsync(2, TimeSpan.FromSeconds(1), CancellationToken.None);
        replayed.Records.Select(r => r.StoreSku).ShouldBe(["SKU-RQ-1", "SKU-RQ-2"]);
        await queue.AcknowledgeLeaseAsync(replayed, CancellationToken.None);
    }
}
