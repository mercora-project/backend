using System.Diagnostics;
using Mercora.Application.Abstractions;
using Mercora.Application.Catalog.ResolveListingMatch;
using Mercora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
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

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var batch = await queue.DequeueBatchAsync(BatchSize, DequeueTimeout, stoppingToken);
                if (batch.Count == 0)
                {
                    continue;
                }

                var stopwatch = Stopwatch.StartNew();

                using var scope = scopeFactory.CreateScope();
                var ingestionService = scope.ServiceProvider.GetRequiredService<IBulkListingIngestionService>();

                var result = await ingestionService.IngestBatchAsync(batch, stoppingToken);

                stopwatch.Stop();

                logger.LogInformation(
                    "Ingested batch of {Total} listings: {New} new, {Updated} updated, {Confirmed} prices confirmed, {Periods} new price periods in {ElapsedMs}ms.",
                    result.TotalProcessed,
                    result.NewListingsCreated,
                    result.ExistingListingsUpdated,
                    result.PricesConfirmed,
                    result.PricePeriodsOpened,
                    stopwatch.ElapsedMilliseconds);

                if (result.NewListingsCreated > 0)
                {
                    await ProcessUnmatchedListingsAsync(scope, batch, stoppingToken);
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

    private static async Task ProcessUnmatchedListingsAsync(
        IServiceScope scope,
        IReadOnlyList<Mercora.Application.Ingestion.ScrapedListingRecord> batch,
        CancellationToken cancellationToken)
    {
        var dbContext = scope.ServiceProvider.GetService<AppDbContext>();
        var resolveHandler = scope.ServiceProvider.GetService<ResolveListingMatchHandler>();
        var indexService = scope.ServiceProvider.GetService<IProductIndexService>();

        if (dbContext is null || resolveHandler is null || indexService is null)
        {
            return;
        }

        var signalBySku = new Dictionary<(Guid StoreId, string StoreSku), (string? Model, string? Mpn, string? Ean, string? CategoryPath)>();
        foreach (var r in batch)
        {
            if (!signalBySku.ContainsKey((r.StoreId, r.StoreSku)))
            {
                signalBySku[(r.StoreId, r.StoreSku)] = ExtractSignals(r.RawAttributesJson);
            }
        }

        var limit = batch.Count > 0 ? batch.Count : 50;
        var pendingListings = await dbContext.StoreListings
            .Where(l => l.MatchStatus == Domain.Enums.MatchStatus.Pending)
            .OrderBy(l => l.CreatedAt)
            .Take(limit)
            .Select(l => new { l.Id, l.StoreId, l.StoreSku, l.RawAttributesJson })
            .ToListAsync(cancellationToken);

        foreach (var item in pendingListings)
        {
            if (!signalBySku.TryGetValue((item.StoreId, item.StoreSku), out var signals))
            {
                signals = ExtractSignals(item.RawAttributesJson);
            }

            var matchResult = await resolveHandler.HandleAsync(
                new ResolveListingMatchCommand(item.Id, EanOrUpc: signals.Ean, Model: signals.Model, Mpn: signals.Mpn, CategoryPath: signals.CategoryPath),
                cancellationToken);

            if (matchResult.IsSuccess && matchResult.Value.CanonicalProductId.HasValue)
            {
                var canonical = await dbContext.CanonicalProducts
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == matchResult.Value.CanonicalProductId.Value, cancellationToken);

                if (canonical is not null)
                {
                    await indexService.IndexProductAsync(canonical, cancellationToken);
                }
            }
        }
    }

    private static (string? Model, string? Mpn, string? Ean, string? CategoryPath) ExtractSignals(string? rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return (null, null, null, null);
        }

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            string? model = root.TryGetProperty("model_number", out var mProp) && mProp.ValueKind == System.Text.Json.JsonValueKind.String ? mProp.GetString() : null;
            string? mpn = root.TryGetProperty("mpn", out var mpnProp) && mpnProp.ValueKind == System.Text.Json.JsonValueKind.String ? mpnProp.GetString() : null;
            string? ean = root.TryGetProperty("ean_or_upc", out var eanProp) && eanProp.ValueKind == System.Text.Json.JsonValueKind.String ? eanProp.GetString() : null;
            string? cat = root.TryGetProperty("category_path", out var catProp) && catProp.ValueKind == System.Text.Json.JsonValueKind.String ? catProp.GetString() : null;
            return (model, mpn, ean, cat);
        }
        catch
        {
            return (null, null, null, null);
        }
    }
}
