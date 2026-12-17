using Mercora.Application.Ingestion;
using Mercora.Infrastructure.Ingestion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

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
}
