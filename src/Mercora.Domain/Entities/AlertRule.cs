using Mercora.Domain.Common;
using Mercora.Domain.Enums;

namespace Mercora.Domain.Entities;

public sealed class AlertRule : Entity<Guid>
{
    private AlertRule()
    {
    }

    private AlertRule(
        Guid id,
        Guid organizationId,
        string name,
        AlertRuleType ruleType,
        Guid? canonicalProductId,
        Guid? storeId,
        string? countryCode,
        string? brand,
        decimal? thresholdPrice,
        string? thresholdCurrency,
        decimal? minDropPercent,
        string? monitoredSellerName,
        string webhookUrl,
        string? webhookSecret,
        bool isActive,
        DateTimeOffset now)
    {
        Id = id;
        OrganizationId = organizationId;
        Name = name;
        RuleType = ruleType;
        CanonicalProductId = canonicalProductId;
        StoreId = storeId;
        CountryCode = countryCode;
        Brand = brand;
        ThresholdPrice = thresholdPrice;
        ThresholdCurrency = thresholdCurrency;
        MinDropPercent = minDropPercent;
        MonitoredSellerName = monitoredSellerName;
        WebhookUrl = webhookUrl;
        WebhookSecret = webhookSecret;
        IsActive = isActive;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid OrganizationId { get; private set; }

    public string Name { get; private set; } = null!;

    public AlertRuleType RuleType { get; private set; }

    public Guid? CanonicalProductId { get; private set; }

    public Guid? StoreId { get; private set; }

    public string? CountryCode { get; private set; }

    public string? Brand { get; private set; }

    public decimal? ThresholdPrice { get; private set; }

    public string? ThresholdCurrency { get; private set; }

    public decimal? MinDropPercent { get; private set; }

    public string? MonitoredSellerName { get; private set; }

    public string WebhookUrl { get; private set; } = null!;

    public string? WebhookSecret { get; private set; }

    public bool IsActive { get; private set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<AlertRule> Create(
        Guid organizationId,
        string? name,
        AlertRuleType ruleType,
        string? webhookUrl,
        DateTimeOffset now,
        Guid? canonicalProductId = null,
        Guid? storeId = null,
        string? countryCode = null,
        string? brand = null,
        decimal? thresholdPrice = null,
        string? thresholdCurrency = null,
        decimal? minDropPercent = null,
        string? monitoredSellerName = null,
        string? webhookSecret = null,
        bool isActive = true)
    {
        if (organizationId == Guid.Empty)
        {
            return Result.Fail<AlertRule>(Error.Invalid("Organization ID is required."));
        }

        var validation = ValidateFields(
            name,
            ruleType,
            webhookUrl,
            countryCode,
            brand,
            thresholdPrice,
            thresholdCurrency,
            minDropPercent,
            monitoredSellerName,
            webhookSecret);

        if (validation.IsFailure)
        {
            return Result.Fail<AlertRule>(validation.Error);
        }

        var normalizedCurrency = ruleType == AlertRuleType.MapViolation
            ? (string.IsNullOrWhiteSpace(thresholdCurrency) ? "AED" : thresholdCurrency.Trim().ToUpperInvariant())
            : NormalizeUpper(thresholdCurrency);

        return Result.Ok(new AlertRule(
            Guid.NewGuid(),
            organizationId,
            name!.Trim(),
            ruleType,
            canonicalProductId == Guid.Empty ? null : canonicalProductId,
            storeId == Guid.Empty ? null : storeId,
            NormalizeUpper(countryCode),
            NormalizeOptional(brand),
            ruleType == AlertRuleType.MapViolation ? thresholdPrice : null,
            normalizedCurrency,
            ruleType == AlertRuleType.PriceDropPercent ? minDropPercent : null,
            ruleType is AlertRuleType.BuyBoxLost or AlertRuleType.BuyBoxWon ? NormalizeOptional(monitoredSellerName) : null,
            webhookUrl!.Trim(),
            NormalizeOptional(webhookSecret),
            isActive,
            RequireUtc(now)));
    }

    public Result Update(
        string? name,
        AlertRuleType ruleType,
        string? webhookUrl,
        bool isActive,
        DateTimeOffset now,
        Guid? canonicalProductId = null,
        Guid? storeId = null,
        string? countryCode = null,
        string? brand = null,
        decimal? thresholdPrice = null,
        string? thresholdCurrency = null,
        decimal? minDropPercent = null,
        string? monitoredSellerName = null,
        string? webhookSecret = null,
        bool clearWebhookSecret = false)
    {
        var validation = ValidateFields(
            name,
            ruleType,
            webhookUrl,
            countryCode,
            brand,
            thresholdPrice,
            thresholdCurrency,
            minDropPercent,
            monitoredSellerName,
            clearWebhookSecret ? null : webhookSecret);

        if (validation.IsFailure)
        {
            return validation;
        }

        Name = name!.Trim();
        RuleType = ruleType;
        CanonicalProductId = canonicalProductId == Guid.Empty ? null : canonicalProductId;
        StoreId = storeId == Guid.Empty ? null : storeId;
        CountryCode = NormalizeUpper(countryCode);
        Brand = NormalizeOptional(brand);
        ThresholdPrice = ruleType == AlertRuleType.MapViolation ? thresholdPrice : null;
        ThresholdCurrency = ruleType == AlertRuleType.MapViolation
            ? (string.IsNullOrWhiteSpace(thresholdCurrency) ? "AED" : thresholdCurrency.Trim().ToUpperInvariant())
            : NormalizeUpper(thresholdCurrency);
        MinDropPercent = ruleType == AlertRuleType.PriceDropPercent ? minDropPercent : null;
        MonitoredSellerName = ruleType is AlertRuleType.BuyBoxLost or AlertRuleType.BuyBoxWon
            ? NormalizeOptional(monitoredSellerName)
            : null;
        WebhookUrl = webhookUrl!.Trim();

        if (clearWebhookSecret)
        {
            WebhookSecret = null;
        }
        else if (webhookSecret is not null)
        {
            WebhookSecret = NormalizeOptional(webhookSecret);
        }

        IsActive = isActive;
        UpdatedAt = RequireUtc(now);

        return Result.Ok();
    }

    public void SetActive(bool isActive, DateTimeOffset now)
    {
        IsActive = isActive;
        UpdatedAt = RequireUtc(now);
    }

    private static Result ValidateFields(
        string? name,
        AlertRuleType ruleType,
        string? webhookUrl,
        string? countryCode,
        string? brand,
        decimal? thresholdPrice,
        string? thresholdCurrency,
        decimal? minDropPercent,
        string? monitoredSellerName,
        string? webhookSecret)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Result.Fail(Error.Invalid("Alert rule name is required."));
        }

        if (name.Trim().Length > 150)
        {
            return Result.Fail(Error.Invalid("Alert rule name must be 150 characters or fewer."));
        }

        if (!string.IsNullOrWhiteSpace(countryCode) && countryCode.Trim().Length > 10)
        {
            return Result.Fail(Error.Invalid("CountryCode must be 10 characters or fewer."));
        }

        if (!string.IsNullOrWhiteSpace(brand) && brand.Trim().Length > 100)
        {
            return Result.Fail(Error.Invalid("Brand must be 100 characters or fewer."));
        }

        if (!string.IsNullOrWhiteSpace(thresholdCurrency) && thresholdCurrency.Trim().Length > 3)
        {
            return Result.Fail(Error.Invalid("ThresholdCurrency must be 3 characters or fewer."));
        }

        if (!string.IsNullOrWhiteSpace(monitoredSellerName) && monitoredSellerName.Trim().Length > 255)
        {
            return Result.Fail(Error.Invalid("MonitoredSellerName must be 255 characters or fewer."));
        }

        if (!string.IsNullOrWhiteSpace(webhookSecret) && webhookSecret.Trim().Length > 128)
        {
            return Result.Fail(Error.Invalid("WebhookSecret must be 128 characters or fewer."));
        }

        if (string.IsNullOrWhiteSpace(webhookUrl) ||
            webhookUrl.Trim().Length > 2048 ||
            !Uri.TryCreate(webhookUrl.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return Result.Fail(Error.Invalid("A valid absolute http or https webhook URL is required."));
        }

        if (ruleType == AlertRuleType.MapViolation && (!thresholdPrice.HasValue || thresholdPrice.Value <= 0))
        {
            return Result.Fail(Error.Invalid("ThresholdPrice must be greater than zero for MapViolation rules."));
        }

        if (ruleType == AlertRuleType.PriceDropPercent &&
            (!minDropPercent.HasValue || minDropPercent.Value <= 0 || minDropPercent.Value > 100))
        {
            return Result.Fail(Error.Invalid("MinDropPercent must be greater than 0 and at most 100 for PriceDropPercent rules."));
        }

        if (ruleType is AlertRuleType.BuyBoxLost or AlertRuleType.BuyBoxWon &&
            string.IsNullOrWhiteSpace(monitoredSellerName))
        {
            return Result.Fail(Error.Invalid("MonitoredSellerName is required for BuyBoxLost and BuyBoxWon rules."));
        }

        return Result.Ok();
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeUpper(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
