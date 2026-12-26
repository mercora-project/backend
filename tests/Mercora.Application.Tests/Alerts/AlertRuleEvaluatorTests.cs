using Mercora.Application.Alerts;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Shouldly;

namespace Mercora.Application.Tests.Alerts;

public class AlertRuleEvaluatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private static ChangePeriodContext BuildContext(
        string currency = "AED",
        decimal? price = 1000m,
        decimal? previousPrice = 1200m,
        decimal? changePercent = -16.67m,
        bool inStock = true,
        string? seller = "Amazon.ae",
        string? previousSeller = null,
        bool priceChanged = true,
        bool stockChanged = false,
        bool sellerChanged = false,
        string country = "AE",
        string? brand = "Sony")
        => new(
            PeriodId: 1,
            StoreListingId: Guid.NewGuid(),
            CanonicalProductId: Guid.NewGuid(),
            MasterSku: "MERC-1",
            ProductTitle: "Sony Headphones",
            Brand: brand,
            StoreId: Guid.NewGuid(),
            StoreName: "Amazon",
            CountryCode: country,
            StoreSku: "SKU-1",
            Url: "https://www.amazon.ae/dp/1",
            Currency: currency,
            Price: price,
            PreviousPrice: previousPrice,
            PriceChangePercent: changePercent,
            InStock: inStock,
            SellerName: seller,
            PreviousSellerName: previousSeller,
            IsFirstParty: true,
            PriceChanged: priceChanged,
            StockChanged: stockChanged,
            SellerChanged: sellerChanged,
            StartedAt: Now);

    [Fact]
    public void PriceDropPercent_matches_when_drop_meets_threshold_and_respects_scope()
    {
        var rule = AlertRule.Create(
            Guid.NewGuid(), "Drop 15%", AlertRuleType.PriceDropPercent, "https://example.com/hook", Now,
            countryCode: "AE", brand: "Sony", minDropPercent: 15m).Value;

        AlertRuleEvaluator.IsMatch(rule, BuildContext(changePercent: -16.67m)).ShouldBeTrue();
        AlertRuleEvaluator.IsMatch(rule, BuildContext(changePercent: -10.0m)).ShouldBeFalse();
        AlertRuleEvaluator.IsMatch(rule, BuildContext(changePercent: -20.0m, country: "SA")).ShouldBeFalse();
        AlertRuleEvaluator.IsMatch(rule, BuildContext(changePercent: -20.0m, brand: "Apple")).ShouldBeFalse();
    }

    [Fact]
    public void MapViolation_converts_sar_price_to_aed_threshold()
    {
        var rule = AlertRule.Create(
            Guid.NewGuid(), "MAP 1000 AED", AlertRuleType.MapViolation, "https://example.com/hook", Now,
            thresholdPrice: 1000m, thresholdCurrency: "AED").Value;

        var violatingSar = BuildContext(currency: "SAR", price: 950m, priceChanged: true);
        AlertRuleEvaluator.IsMatch(rule, violatingSar).ShouldBeTrue();

        var compliantSar = BuildContext(currency: "SAR", price: 1100m, priceChanged: true);
        AlertRuleEvaluator.IsMatch(rule, compliantSar).ShouldBeFalse();

        var oosSar = BuildContext(currency: "SAR", price: 500m, inStock: false, priceChanged: true);
        AlertRuleEvaluator.IsMatch(rule, oosSar).ShouldBeFalse();
    }

    [Fact]
    public void OutOfStock_and_Restock_match_only_on_stock_transitions()
    {
        var oosRule = AlertRule.Create(Guid.NewGuid(), "OOS", AlertRuleType.OutOfStock, "https://example.com/hook", Now).Value;
        var restockRule = AlertRule.Create(Guid.NewGuid(), "Restock", AlertRuleType.Restock, "https://example.com/hook", Now).Value;

        var wentOos = BuildContext(price: null, inStock: false, priceChanged: false, stockChanged: true);
        AlertRuleEvaluator.IsMatch(oosRule, wentOos).ShouldBeTrue();
        AlertRuleEvaluator.IsMatch(restockRule, wentOos).ShouldBeFalse();

        var restocked = BuildContext(price: 1000m, inStock: true, priceChanged: false, stockChanged: true);
        AlertRuleEvaluator.IsMatch(restockRule, restocked).ShouldBeTrue();
        AlertRuleEvaluator.IsMatch(oosRule, restocked).ShouldBeFalse();
    }

    [Fact]
    public void BuyBoxLost_and_BuyBoxWon_match_monitored_seller_case_insensitively()
    {
        var lostRule = AlertRule.Create(Guid.NewGuid(), "Lost", AlertRuleType.BuyBoxLost, "https://example.com/hook", Now, monitoredSellerName: "Amazon.ae").Value;
        var wonRule = AlertRule.Create(Guid.NewGuid(), "Won", AlertRuleType.BuyBoxWon, "https://example.com/hook", Now, monitoredSellerName: "Amazon.ae").Value;

        var lostEvent = BuildContext(seller: "3P Seller", previousSeller: "amazon.ae", priceChanged: false, sellerChanged: true);
        AlertRuleEvaluator.IsMatch(lostRule, lostEvent).ShouldBeTrue();
        AlertRuleEvaluator.IsMatch(wonRule, lostEvent).ShouldBeFalse();

        var wonEvent = BuildContext(seller: "AMAZON.AE", previousSeller: "3P Seller", priceChanged: false, sellerChanged: true);
        AlertRuleEvaluator.IsMatch(wonRule, wonEvent).ShouldBeTrue();
        AlertRuleEvaluator.IsMatch(lostRule, wonEvent).ShouldBeFalse();
    }
}
