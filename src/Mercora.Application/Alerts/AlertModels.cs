using Mercora.Domain.Enums;

namespace Mercora.Application.Alerts;

public sealed record ChangePeriodContext(
    long PeriodId,
    Guid StoreListingId,
    Guid? CanonicalProductId,
    string? MasterSku,
    string ProductTitle,
    string? Brand,
    Guid StoreId,
    string StoreName,
    string CountryCode,
    string StoreSku,
    string Url,
    string Currency,
    decimal? Price,
    decimal? PreviousPrice,
    decimal? PriceChangePercent,
    bool InStock,
    string? SellerName,
    string? PreviousSellerName,
    bool? IsFirstParty,
    bool PriceChanged,
    bool StockChanged,
    bool SellerChanged,
    DateTimeOffset StartedAt);

public sealed record DueAlertDeliveryItem(
    Mercora.Domain.Entities.AlertDelivery Delivery,
    string WebhookUrl,
    string? WebhookSecret,
    AlertRuleType RuleType);

public sealed record WebhookSendResult(
    bool IsSuccess,
    int? StatusCode,
    string? Error);

public sealed record AlertEvaluationResult(
    int PeriodsScanned,
    int DeliveriesCreated,
    long NewCheckpointId);

public sealed record AlertDeliveryBatchResult(
    int Attempted,
    int Delivered,
    int Failed,
    int DeadLettered);

public sealed record TestWebhookResultDto(
    bool Delivered,
    int? StatusCode,
    string? Error,
    long ElapsedMs);

public sealed record AlertRuleDto(
    Guid Id,
    Guid OrganizationId,
    string Name,
    string RuleType,
    Guid? CanonicalProductId,
    Guid? StoreId,
    string? CountryCode,
    string? Brand,
    decimal? ThresholdPrice,
    string? ThresholdCurrency,
    decimal? MinDropPercent,
    string? MonitoredSellerName,
    string WebhookUrl,
    bool HasWebhookSecret,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AlertDeliveryDto(
    Guid Id,
    Guid AlertRuleId,
    long ListingPricePeriodId,
    Guid StoreListingId,
    Guid? CanonicalProductId,
    string Status,
    string PayloadJson,
    int AttemptCount,
    DateTimeOffset NextAttemptAt,
    DateTimeOffset? DeliveredAt,
    int? LastHttpStatusCode,
    string? LastError,
    DateTimeOffset CreatedAt);

public sealed record CreateAlertRuleCommand(
    Guid OrganizationId,
    string? Name,
    AlertRuleType RuleType,
    string? WebhookUrl,
    Guid? CanonicalProductId = null,
    Guid? StoreId = null,
    string? CountryCode = null,
    string? Brand = null,
    decimal? ThresholdPrice = null,
    string? ThresholdCurrency = null,
    decimal? MinDropPercent = null,
    string? MonitoredSellerName = null,
    string? WebhookSecret = null,
    bool IsActive = true);

public sealed record UpdateAlertRuleCommand(
    Guid RuleId,
    Guid OrganizationId,
    string? Name,
    AlertRuleType RuleType,
    string? WebhookUrl,
    bool IsActive,
    Guid? CanonicalProductId = null,
    Guid? StoreId = null,
    string? CountryCode = null,
    string? Brand = null,
    decimal? ThresholdPrice = null,
    string? ThresholdCurrency = null,
    decimal? MinDropPercent = null,
    string? MonitoredSellerName = null,
    string? WebhookSecret = null,
    bool ClearWebhookSecret = false);
