using System.Diagnostics;
using System.Text.Json;
using Mercora.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mercora.Worker;

public sealed class ListingIngestionWorker(
    IServiceScopeFactory scopeFactory,
    IListingIngestionQueue queue,
    ILogger<ListingIngestionWorker> logger) : BackgroundService
{
    private const int BatchSize = 500;
    private static readonly TimeSpan DequeueTimeout = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Listing Ingestion Worker started. Awaiting scraped batches...");

        var recoveredCount = await queue.RecoverProcessingQueueAsync(stoppingToken);
        if (recoveredCount > 0)
        {
            logger.LogWarning("Recovered {Count} unacknowledged items from Redis processing queue.", recoveredCount);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var lease = await queue.DequeueLeaseAsync(BatchSize, DequeueTimeout, stoppingToken);
                if (lease.RawItemCount == 0 && lease.Records.Count == 0)
                {
                    continue;
                }

                if (lease.Records.Count == 0)
                {
                    await queue.AcknowledgeLeaseAsync(lease, stoppingToken);
                    continue;
                }

                var stopwatch = Stopwatch.StartNew();

                using var scope = scopeFactory.CreateScope();
                var ingestionService = scope.ServiceProvider.GetRequiredService<IBulkListingIngestionService>();

                Mercora.Application.Ingestion.BulkListingIngestionResult result;
                try
                {
                    result = await ingestionService.IngestBatchAsync(lease.Records, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    await queue.RequeueLeaseAsync(lease, CancellationToken.None);
                    break;
                }
                catch (Exception ex)
                {
                    await queue.RequeueLeaseAsync(lease, CancellationToken.None);
                    logger.LogError(ex, "Bulk ingestion failed for batch of {Count} items; lease requeued.", lease.Records.Count);
                    await Task.Delay(1000, stoppingToken);
                    continue;
                }

                if (result.QuarantinedRecords is { Count: > 0 })
                {
                    foreach (var quarantined in result.QuarantinedRecords)
                    {
                        var rawJson = JsonSerializer.Serialize(quarantined.Record);
                        await queue.SendToDeadLetterAsync(rawJson, quarantined.Reason, stoppingToken);
                    }
                }

                await queue.AcknowledgeLeaseAsync(lease, stoppingToken);

                stopwatch.Stop();

                logger.LogInformation(
                    "Ingested batch of {Total} listings: {New} new, {Updated} updated, {Confirmed} prices confirmed, {Periods} new price periods, {Quarantined} quarantined, {Stale} stale skipped in {ElapsedMs}ms.",
                    result.TotalProcessed,
                    result.NewListingsCreated,
                    result.ExistingListingsUpdated,
                    result.PricesConfirmed,
                    result.PricePeriodsOpened,
                    result.QuarantinedCount,
                    result.StaleSkippedCount,
                    stopwatch.ElapsedMilliseconds);

                if (result.AffectedCanonicalProductIds is { Count: > 0 })
                {
                    try
                    {
                        var indexService = scope.ServiceProvider.GetService<IProductIndexService>();
                        if (indexService is not null)
                        {
                            await indexService.SyncProductsByIdsAsync(result.AffectedCanonicalProductIds, stoppingToken);
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Failed to sync {Count} affected canonical products to Elasticsearch.", result.AffectedCanonicalProductIds.Count);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unexpected error in Listing Ingestion Worker processing loop.");
                await Task.Delay(1000, stoppingToken);
            }
        }

        logger.LogInformation("Listing Ingestion Worker stopping.");
    }
}
