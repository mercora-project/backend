using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Shouldly;

namespace Mercora.Domain.Tests.Entities;

public class CreditLedgerEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_initializes_ledger_entry_correctly()
    {
        var orgId = Guid.NewGuid();
        var result = CreditLedgerEntry.Create(
            orgId,
            amount: 10000,
            balanceAfter: 10000,
            CreditTransactionType.PackagePurchase,
            "idemp_123",
            "{\"pack\": \"Starter10K\"}",
            Now);

        result.IsSuccess.ShouldBeTrue();
        var entry = result.Value;

        entry.Id.ShouldNotBe(Guid.Empty);
        entry.OrganizationId.ShouldBe(orgId);
        entry.Amount.ShouldBe(10000);
        entry.BalanceAfter.ShouldBe(10000);
        entry.TransactionType.ShouldBe(CreditTransactionType.PackagePurchase);
        entry.IdempotencyKey.ShouldBe("idemp_123");
        entry.MetadataJson.ShouldBe("{\"pack\": \"Starter10K\"}");
        entry.CreatedAt.ShouldBe(Now);
    }

    [Fact]
    public void Create_fails_when_organization_id_is_empty()
    {
        var result = CreditLedgerEntry.Create(
            Guid.Empty, 100, 100, CreditTransactionType.Bonus, null, null, Now);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Create_fails_when_amount_is_zero()
    {
        var result = CreditLedgerEntry.Create(
            Guid.NewGuid(), 0, 100, CreditTransactionType.Bonus, null, null, Now);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Create_fails_when_balance_after_is_negative()
    {
        var result = CreditLedgerEntry.Create(
            Guid.NewGuid(), -10, -5, CreditTransactionType.ApiRequest, null, null, Now);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Create_succeeds_for_negative_deductions_with_valid_balance()
    {
        var result = CreditLedgerEntry.Create(
            Guid.NewGuid(), -1, 9999, CreditTransactionType.ApiRequest, "req_1", null, Now);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Amount.ShouldBe(-1);
        result.Value.BalanceAfter.ShouldBe(9999);
    }
}
