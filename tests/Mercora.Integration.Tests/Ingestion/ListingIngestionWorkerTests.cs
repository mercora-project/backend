using Mercora.Application.Abstractions;
using Mercora.Application.Ingestion;
using Mercora.Infrastructure.Ingestion;
using Mercora.Integration.Tests.Fakes;
using Mercora.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Mercora.Integration.Tests.Ingestion;

public class ListingIngestionWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Worker_consumes_queued_records_and_invokes_bulk_ingestion()
    {
        var services = new ServiceCollection();
        var fakeBulkService = new FakeBulkListingIngestionService();
        services.AddSingleton<IBulkListingIngestionService>(fakeBulkService);
        var serviceProvider = services.BuildServiceProvider();
        var scopeFactory = serviceProvider.GetRequiredService<IServiceScopeFactory>();

        var config = new ConfigurationBuilder().Build();
        var queueKey = $"mercora:test_wrk_{Guid.NewGuid():N}";
        using var queue = new RedisListingIngestionQueue(config, NullLogger<RedisListingIngestionQueue>.Instance, queueKey);

        var records = new List<ScrapedListingRecord>
        {
            new(Guid.NewGuid(), "SKU-WRK-1", "https://amazon.ae/p1", "Test Product 1", "Brand 1", 100m, 150m, true, "Seller 1", true, "{}", Now),
            new(Guid.NewGuid(), "SKU-WRK-2", "https://amazon.ae/p2", "Test Product 2", "Brand 2", 200m, null, true, "Seller 2", false, "{}", Now)
        };

        await queue.EnqueueBatchAsync(records, CancellationToken.None);

        var worker = new ListingIngestionWorker(scopeFactory, queue, NullLogger<ListingIngestionWorker>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await worker.StartAsync(cts.Token);
        await Task.Delay(500, CancellationToken.None);
        await worker.StopAsync(CancellationToken.None);

        fakeBulkService.IngestBatchCallCount.ShouldBeGreaterThanOrEqualTo(1);
        fakeBulkService.IngestedRecords.Count.ShouldBe(2);
        fakeBulkService.IngestedRecords[0].StoreSku.ShouldBe("SKU-WRK-1");
        fakeBulkService.IngestedRecords[1].StoreSku.ShouldBe("SKU-WRK-2");
    }
}
