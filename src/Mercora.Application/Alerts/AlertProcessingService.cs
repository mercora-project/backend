using System.Text.Json;
using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;

namespace Mercora.Application.Alerts;

public sealed class AlertProcessingService(
    IAlertRepository alertRepository,
    IWebhookSender webhookSender,
    TimeProvider timeProvider)
{
    public const string EvaluatorCheckpointKey = "alert_evaluator_last_period_id";

    private static readonly JsonSerializerOptions SnakeCaseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public async Task<AlertEvaluationResult> EvaluatePendingPeriodsAsync(
        int maxPeriods = 200,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var lastId = await alertRepository.GetCheckpointAsync(EvaluatorCheckpointKey, cancellationToken);
        var periods = await alertRepository.GetChangePeriodsAfterAsync(lastId, maxPeriods, cancellationToken);

        if (periods.Count == 0)
        {
            return new AlertEvaluationResult(0, 0, lastId);
        }

        var activeRules = await alertRepository.GetActiveRulesAsync(cancellationToken);
        var pendingDeliveries = new List<AlertDelivery>();

        if (activeRules.Count > 0)
        {
            foreach (var period in periods)
            {
                foreach (var rule in activeRules)
                {
                    if (!AlertRuleEvaluator.IsMatch(rule, period))
                    {
                        continue;
                    }

                    var payload = JsonSerializer.Serialize(new
                    {
                        event_type = rule.RuleType.ToString(),
                        rule_id = rule.Id,
                        rule_name = rule.Name,
                        period_id = period.PeriodId,
                        occurred_at = period.StartedAt,
                        store_listing_id = period.StoreListingId,
                        canonical_product_id = period.CanonicalProductId,
                        master_sku = period.MasterSku,
                        product_title = period.ProductTitle,
                        brand = period.Brand,
                        store_id = period.StoreId,
                        store_name = period.StoreName,
                        country_code = period.CountryCode,
                        store_sku = period.StoreSku,
                        url = period.Url,
                        currency = period.Currency,
                        price = period.Price,
                        previous_price = period.PreviousPrice,
                        price_change_percent = period.PriceChangePercent,
                        in_stock = period.InStock,
                        seller_name = period.SellerName,
                        previous_seller_name = period.PreviousSellerName,
                        is_first_party = period.IsFirstParty
                    }, SnakeCaseOptions);

                    var delivery = AlertDelivery.Create(
                        rule.Id,
                        rule.OrganizationId,
                        period.PeriodId,
                        period.StoreListingId,
                        period.CanonicalProductId,
                        payload,
                        now);

                    if (delivery.IsSuccess)
                    {
                        pendingDeliveries.Add(delivery.Value);
                    }
                }
            }
        }

        var created = pendingDeliveries.Count > 0
            ? await alertRepository.AddDeliveriesIfMissingAsync(pendingDeliveries, cancellationToken)
            : 0;

        var newCheckpoint = periods.Max(p => p.PeriodId);
        await alertRepository.AdvanceCheckpointAsync(EvaluatorCheckpointKey, newCheckpoint, now, cancellationToken);
        await alertRepository.SaveChangesAsync(cancellationToken);

        return new AlertEvaluationResult(periods.Count, created, newCheckpoint);
    }

    public async Task<AlertDeliveryBatchResult> DispatchDueDeliveriesAsync(
        int maxDeliveries = 50,
        CancellationToken cancellationToken = default)
    {
        const int maxConcurrency = 8;
        const int chunkSize = 10;

        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var dueItems = await alertRepository.GetDueDeliveriesAsync(now, maxDeliveries, cancellationToken);

        if (dueItems.Count == 0)
        {
            return new AlertDeliveryBatchResult(0, 0, 0, 0);
        }

        var delivered = 0;
        var failed = 0;
        var deadLettered = 0;

        using var semaphore = new SemaphoreSlim(maxConcurrency, maxConcurrency);

        foreach (var chunk in dueItems.Chunk(chunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var tasks = chunk.Select(async item =>
            {
                await semaphore.WaitAsync(cancellationToken);
                try
                {
                    var sendResult = await webhookSender.SendAsync(
                        item.WebhookUrl,
                        item.Delivery.PayloadJson,
                        item.RuleType.ToString(),
                        item.Delivery.Id,
                        item.WebhookSecret,
                        cancellationToken);

                    return (Item: item, Result: sendResult, AttemptTime: timeProvider.GetUtcNow().ToUniversalTime());
                }
                finally
                {
                    semaphore.Release();
                }
            }).ToArray();

            var outcomes = await Task.WhenAll(tasks);

            foreach (var outcome in outcomes)
            {
                if (outcome.Result.IsSuccess)
                {
                    outcome.Item.Delivery.MarkDelivered(outcome.Result.StatusCode ?? 200, outcome.AttemptTime);
                    delivered++;
                }
                else
                {
                    outcome.Item.Delivery.MarkFailed(outcome.Result.StatusCode, outcome.Result.Error, outcome.AttemptTime);
                    if (outcome.Item.Delivery.Status == AlertDeliveryStatus.DeadLettered)
                    {
                        deadLettered++;
                    }
                    else
                    {
                        failed++;
                    }
                }
            }

            await alertRepository.SaveChangesAsync(cancellationToken);
        }

        return new AlertDeliveryBatchResult(dueItems.Count, delivered, failed, deadLettered);
    }
}
