using System.Diagnostics;
using System.Text.Json;
using Mercora.Application.Abstractions;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;

namespace Mercora.Application.Alerts;

public sealed class AlertRuleHandlers(
    IAlertRepository alertRepository,
    IWebhookSender webhookSender,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions SnakeCaseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public async Task<IReadOnlyList<AlertRuleDto>> ListRulesAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var rules = await alertRepository.GetRulesByOrganizationAsync(organizationId, cancellationToken);
        return rules.Select(MapRule).ToList();
    }

    public async Task<Result<AlertRuleDto>> CreateRuleAsync(CreateAlertRuleCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var created = AlertRule.Create(
            command.OrganizationId,
            command.Name,
            command.RuleType,
            command.WebhookUrl,
            now,
            command.CanonicalProductId,
            command.StoreId,
            command.CountryCode,
            command.Brand,
            command.ThresholdPrice,
            command.ThresholdCurrency,
            command.MinDropPercent,
            command.MonitoredSellerName,
            command.WebhookSecret,
            command.IsActive);

        if (created.IsFailure)
        {
            return Result.Fail<AlertRuleDto>(created.Error);
        }

        await alertRepository.AddRuleAsync(created.Value, cancellationToken);
        await alertRepository.SaveChangesAsync(cancellationToken);

        return Result.Ok(MapRule(created.Value));
    }

    public async Task<Result<AlertRuleDto>> UpdateRuleAsync(UpdateAlertRuleCommand command, CancellationToken cancellationToken)
    {
        var rule = await alertRepository.GetRuleByIdAsync(command.RuleId, cancellationToken);
        if (rule is null || rule.OrganizationId != command.OrganizationId)
        {
            return Result.Fail<AlertRuleDto>(Error.NotFound("Alert rule not found."));
        }

        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var updated = rule.Update(
            command.Name,
            command.RuleType,
            command.WebhookUrl,
            command.IsActive,
            now,
            command.CanonicalProductId,
            command.StoreId,
            command.CountryCode,
            command.Brand,
            command.ThresholdPrice,
            command.ThresholdCurrency,
            command.MinDropPercent,
            command.MonitoredSellerName,
            command.WebhookSecret,
            command.ClearWebhookSecret);

        if (updated.IsFailure)
        {
            return Result.Fail<AlertRuleDto>(updated.Error);
        }

        await alertRepository.SaveChangesAsync(cancellationToken);
        return Result.Ok(MapRule(rule));
    }

    public async Task<Result> DeleteRuleAsync(Guid ruleId, Guid organizationId, CancellationToken cancellationToken)
    {
        var rule = await alertRepository.GetRuleByIdAsync(ruleId, cancellationToken);
        if (rule is null || rule.OrganizationId != organizationId)
        {
            return Result.Fail(Error.NotFound("Alert rule not found."));
        }

        alertRepository.RemoveRule(rule);
        await alertRepository.SaveChangesAsync(cancellationToken);
        return Result.Ok();
    }

    public async Task<Result<TestWebhookResultDto>> TestRuleWebhookAsync(
        Guid ruleId,
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        var rule = await alertRepository.GetRuleByIdAsync(ruleId, cancellationToken);
        if (rule is null || rule.OrganizationId != organizationId)
        {
            return Result.Fail<TestWebhookResultDto>(Error.NotFound("Alert rule not found."));
        }

        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var payload = JsonSerializer.Serialize(new
        {
            event_type = "TestPing",
            rule_id = rule.Id,
            rule_name = rule.Name,
            rule_type = rule.RuleType.ToString(),
            sent_at = now
        }, SnakeCaseOptions);

        var sw = Stopwatch.StartNew();
        var sendResult = await webhookSender.SendAsync(
            rule.WebhookUrl,
            payload,
            "TestPing",
            Guid.NewGuid(),
            rule.WebhookSecret,
            cancellationToken);
        sw.Stop();

        return Result.Ok(new TestWebhookResultDto(
            sendResult.IsSuccess,
            sendResult.StatusCode,
            sendResult.Error,
            sw.ElapsedMilliseconds));
    }

    public async Task<Result<AlertDeliveryDto>> RetryDeliveryAsync(
        Guid deliveryId,
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        var delivery = await alertRepository.GetDeliveryByIdAsync(deliveryId, cancellationToken);
        if (delivery is null || delivery.OrganizationId != organizationId)
        {
            return Result.Fail<AlertDeliveryDto>(Error.NotFound("Alert delivery not found."));
        }

        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var requeueResult = delivery.RequeueForRetry(now);
        if (requeueResult.IsFailure)
        {
            return Result.Fail<AlertDeliveryDto>(requeueResult.Error);
        }

        await alertRepository.SaveChangesAsync(cancellationToken);
        return Result.Ok(MapDelivery(delivery));
    }

    public async Task<(IReadOnlyList<AlertDeliveryDto> Items, long TotalCount)> ListDeliveriesAsync(
        Guid organizationId,
        Guid? ruleId,
        AlertDeliveryStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var safePage = page < 1 ? 1 : page;
        var safeSize = pageSize is < 1 or > 100 ? 50 : pageSize;
        var (items, total) = await alertRepository.GetDeliveriesByOrganizationAsync(
            organizationId,
            ruleId,
            status,
            safePage,
            safeSize,
            cancellationToken);

        return (items.Select(MapDelivery).ToList(), total);
    }

    private static AlertRuleDto MapRule(AlertRule r) => new(
        r.Id,
        r.OrganizationId,
        r.Name,
        r.RuleType.ToString(),
        r.CanonicalProductId,
        r.StoreId,
        r.CountryCode,
        r.Brand,
        r.ThresholdPrice,
        r.ThresholdCurrency,
        r.MinDropPercent,
        r.MonitoredSellerName,
        r.WebhookUrl,
        !string.IsNullOrEmpty(r.WebhookSecret),
        r.IsActive,
        r.CreatedAt,
        r.UpdatedAt);

    private static AlertDeliveryDto MapDelivery(AlertDelivery d) => new(
        d.Id,
        d.AlertRuleId,
        d.ListingPricePeriodId,
        d.StoreListingId,
        d.CanonicalProductId,
        d.Status.ToString(),
        d.PayloadJson,
        d.AttemptCount,
        d.NextAttemptAt,
        d.DeliveredAt,
        d.LastHttpStatusCode,
        d.LastError,
        d.CreatedAt);
}
