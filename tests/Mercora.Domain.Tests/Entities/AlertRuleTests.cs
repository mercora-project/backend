using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Shouldly;

namespace Mercora.Domain.Tests.Entities;

public class AlertRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_validates_map_violation_threshold_price()
    {
        var orgId = Guid.NewGuid();
        var missing = AlertRule.Create(orgId, "MAP", AlertRuleType.MapViolation, "https://example.com/hook", Now);
        missing.IsFailure.ShouldBeTrue();

        var zero = AlertRule.Create(orgId, "MAP", AlertRuleType.MapViolation, "https://example.com/hook", Now, thresholdPrice: 0m);
        zero.IsFailure.ShouldBeTrue();

        var valid = AlertRule.Create(orgId, "MAP", AlertRuleType.MapViolation, "https://example.com/hook", Now, thresholdPrice: 999.50m);
        valid.IsSuccess.ShouldBeTrue();
        valid.Value.ThresholdCurrency.ShouldBe("AED");
        valid.Value.ThresholdPrice.ShouldBe(999.50m);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(100.1)]
    public void Create_rejects_invalid_price_drop_percent(double? percent)
    {
        decimal? decimalPercent = percent.HasValue ? (decimal)percent.Value : null;
        var result = AlertRule.Create(
            Guid.NewGuid(),
            "Drop",
            AlertRuleType.PriceDropPercent,
            "https://example.com/hook",
            Now,
            minDropPercent: decimalPercent);

        result.IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData(AlertRuleType.BuyBoxLost)]
    [InlineData(AlertRuleType.BuyBoxWon)]
    public void Create_requires_monitored_seller_name_for_buybox_rules(AlertRuleType ruleType)
    {
        var missing = AlertRule.Create(Guid.NewGuid(), "BB", ruleType, "https://example.com/hook", Now);
        missing.IsFailure.ShouldBeTrue();

        var valid = AlertRule.Create(Guid.NewGuid(), "BB", ruleType, "https://example.com/hook", Now, monitoredSellerName: "Amazon.ae");
        valid.IsSuccess.ShouldBeTrue();
        valid.Value.MonitoredSellerName.ShouldBe("Amazon.ae");
    }

    [Theory]
    [InlineData("ftp://example.com/hook")]
    [InlineData("not-a-url")]
    [InlineData("")]
    [InlineData(null)]
    public void Create_rejects_invalid_webhook_url(string? url)
    {
        var result = AlertRule.Create(Guid.NewGuid(), "OOS", AlertRuleType.OutOfStock, url, Now);
        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Create_succeeds_for_out_of_stock_and_restock_and_normalizes_country()
    {
        var oos = AlertRule.Create(Guid.NewGuid(), "OOS Alert", AlertRuleType.OutOfStock, "https://example.com/hook", Now, countryCode: "ae", brand: " Sony ");
        oos.IsSuccess.ShouldBeTrue();
        oos.Value.CountryCode.ShouldBe("AE");
        oos.Value.Brand.ShouldBe("Sony");

        var restock = AlertRule.Create(Guid.NewGuid(), "Restock Alert", AlertRuleType.Restock, "http://example.com/hook", Now);
        restock.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Update_preserves_updates_and_clears_webhook_secret_explicitly()
    {
        var rule = AlertRule.Create(
            Guid.NewGuid(),
            "Initial",
            AlertRuleType.OutOfStock,
            "https://example.com/hook",
            Now,
            webhookSecret: "initial-secret").Value;

        var keepSecret = rule.Update("Renamed", AlertRuleType.OutOfStock, "https://example.com/hook", true, Now.AddMinutes(1), webhookSecret: null);
        keepSecret.IsSuccess.ShouldBeTrue();
        rule.WebhookSecret.ShouldBe("initial-secret");

        var rotateSecret = rule.Update("Renamed", AlertRuleType.OutOfStock, "https://example.com/hook", true, Now.AddMinutes(2), webhookSecret: "new-secret");
        rotateSecret.IsSuccess.ShouldBeTrue();
        rule.WebhookSecret.ShouldBe("new-secret");

        var clearSecret = rule.Update("Renamed", AlertRuleType.OutOfStock, "https://example.com/hook", true, Now.AddMinutes(3), clearWebhookSecret: true);
        clearSecret.IsSuccess.ShouldBeTrue();
        rule.WebhookSecret.ShouldBeNull();
    }

    [Fact]
    public void Create_rejects_oversized_optional_fields()
    {
        var orgId = Guid.NewGuid();
        AlertRule.Create(orgId, "BadCountry", AlertRuleType.OutOfStock, "https://example.com/hook", Now, countryCode: new string('A', 11)).IsFailure.ShouldBeTrue();
        AlertRule.Create(orgId, "BadBrand", AlertRuleType.OutOfStock, "https://example.com/hook", Now, brand: new string('B', 101)).IsFailure.ShouldBeTrue();
        AlertRule.Create(orgId, "BadCurrency", AlertRuleType.OutOfStock, "https://example.com/hook", Now, thresholdCurrency: "ABCD").IsFailure.ShouldBeTrue();
        AlertRule.Create(orgId, "BadSeller", AlertRuleType.BuyBoxLost, "https://example.com/hook", Now, monitoredSellerName: new string('S', 256)).IsFailure.ShouldBeTrue();
        AlertRule.Create(orgId, "BadSecret", AlertRuleType.OutOfStock, "https://example.com/hook", Now, webhookSecret: new string('X', 129)).IsFailure.ShouldBeTrue();
    }
}
