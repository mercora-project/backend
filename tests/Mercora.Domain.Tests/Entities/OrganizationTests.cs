using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Shouldly;

namespace Mercora.Domain.Tests.Entities;

public class OrganizationTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_initializes_organization_correctly()
    {
        var result = Organization.Create("Acme Retail", "billing@acme.ae", 10000, SubscriptionTier.Starter10K, Now);

        result.IsSuccess.ShouldBeTrue();
        var org = result.Value;

        org.Name.ShouldBe("Acme Retail");
        org.BillingEmail.ShouldBe("billing@acme.ae");
        org.CreditBalance.ShouldBe(10000);
        org.Tier.ShouldBe(SubscriptionTier.Starter10K);
    }

    [Fact]
    public void AddCredits_increases_balance()
    {
        var org = Organization.Create("Acme", "b@a.ae", 500, SubscriptionTier.Starter10K, Now).Value;
        org.AddCredits(1000, Now);

        org.CreditBalance.ShouldBe(1500);
    }

    [Fact]
    public void TryDeductCredits_decreases_balance_when_sufficient()
    {
        var org = Organization.Create("Acme", "b@a.ae", 500, SubscriptionTier.Starter10K, Now).Value;
        var success = org.TryDeductCredits(100, Now);

        success.ShouldBeTrue();
        org.CreditBalance.ShouldBe(400);
    }

    [Fact]
    public void TryDeductCredits_fails_and_preserves_balance_when_insufficient()
    {
        var org = Organization.Create("Acme", "b@a.ae", 50, SubscriptionTier.Starter10K, Now).Value;
        var success = org.TryDeductCredits(100, Now);

        success.ShouldBeFalse();
        org.CreditBalance.ShouldBe(50);
    }
}
