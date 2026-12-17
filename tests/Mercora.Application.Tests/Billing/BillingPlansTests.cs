using Mercora.Application.Billing;
using Shouldly;

namespace Mercora.Application.Tests.Billing;

public class BillingPlansTests
{
    [Fact]
    public void All_plans_have_price_set_to_zero_aed()
    {
        BillingPlans.All.ShouldNotBeEmpty();

        foreach (var plan in BillingPlans.All)
        {
            plan.PriceAed.ShouldBe(0.00m);
            plan.IsFreePromo.ShouldBeTrue();
            plan.Credits.ShouldBeGreaterThan(0);
        }
    }

    [Theory]
    [InlineData("starter_10k", 10000)]
    [InlineData("pro_100k", 100000)]
    [InlineData("enterprise_1m", 1000000)]
    public void FindById_finds_configured_plans(string packageId, int expectedCredits)
    {
        var plan = BillingPlans.FindById(packageId);

        plan.ShouldNotBeNull();
        plan.Credits.ShouldBe(expectedCredits);
        plan.PriceAed.ShouldBe(0.00m);
    }

    [Fact]
    public void FindById_returns_null_when_package_not_found()
    {
        var plan = BillingPlans.FindById("non_existent_pack");

        plan.ShouldBeNull();
    }
}
