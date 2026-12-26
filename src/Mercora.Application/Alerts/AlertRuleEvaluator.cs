using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;

namespace Mercora.Application.Alerts;

public static class AlertRuleEvaluator
{
    public static bool IsMatch(AlertRule rule, ChangePeriodContext context)
    {
        if (!rule.IsActive)
        {
            return false;
        }

        if (rule.CanonicalProductId.HasValue && rule.CanonicalProductId.Value != context.CanonicalProductId)
        {
            return false;
        }

        if (rule.StoreId.HasValue && rule.StoreId.Value != context.StoreId)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(rule.CountryCode) &&
            !string.Equals(rule.CountryCode, context.CountryCode, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(rule.Brand) &&
            !string.Equals(rule.Brand, context.Brand, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return rule.RuleType switch
        {
            AlertRuleType.PriceDropPercent =>
                context.PriceChanged
                && context.PriceChangePercent.HasValue
                && rule.MinDropPercent.HasValue
                && context.PriceChangePercent.Value <= -rule.MinDropPercent.Value,

            AlertRuleType.MapViolation =>
                context.Price.HasValue
                && context.InStock
                && (context.PriceChanged || context.StockChanged)
                && rule.ThresholdPrice.HasValue
                && ExchangeRateHelper.Convert(
                    context.Price.Value,
                    context.Currency,
                    rule.ThresholdCurrency ?? "AED") < rule.ThresholdPrice.Value,

            AlertRuleType.OutOfStock =>
                context.StockChanged && !context.InStock,

            AlertRuleType.Restock =>
                context.StockChanged && context.InStock,

            AlertRuleType.BuyBoxLost =>
                context.SellerChanged
                && !string.IsNullOrWhiteSpace(rule.MonitoredSellerName)
                && string.Equals(context.PreviousSellerName, rule.MonitoredSellerName, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(context.SellerName, rule.MonitoredSellerName, StringComparison.OrdinalIgnoreCase),

            AlertRuleType.BuyBoxWon =>
                context.SellerChanged
                && !string.IsNullOrWhiteSpace(rule.MonitoredSellerName)
                && string.Equals(context.SellerName, rule.MonitoredSellerName, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(context.PreviousSellerName, rule.MonitoredSellerName, StringComparison.OrdinalIgnoreCase),

            _ => false
        };
    }
}
