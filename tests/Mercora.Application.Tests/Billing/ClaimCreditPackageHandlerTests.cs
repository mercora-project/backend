using Mercora.Application.Billing;
using Mercora.Application.Tests.Fakes;
using Shouldly;

namespace Mercora.Application.Tests.Billing;

public class ClaimCreditPackageHandlerTests
{
    [Fact]
    public async Task Successfully_claims_free_credit_package()
    {
        var quotaService = new FakeQuotaService { AvailableCredits = 500 };
        var handler = new ClaimCreditPackageHandler(new ClaimCreditPackageValidator(), quotaService);
        var orgId = Guid.NewGuid();

        var result = await handler.HandleAsync(
            new ClaimCreditPackageCommand(orgId, "starter_10k", "idemp_1"),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.OrganizationId.ShouldBe(orgId);
        result.Value.PackageId.ShouldBe("starter_10k");
        result.Value.CreditsAdded.ShouldBe(10000);
        result.Value.PricePaidAed.ShouldBe(0.00m);
        result.Value.NewBalance.ShouldBe(10500);

        quotaService.LastAddedAmount.ShouldBe(10000);
        quotaService.LastOrganizationId.ShouldBe(orgId);
        quotaService.LastIdempotencyKey.ShouldBe("idemp_1");
    }

    [Fact]
    public async Task Fails_when_package_does_not_exist()
    {
        var quotaService = new FakeQuotaService();
        var handler = new ClaimCreditPackageHandler(new ClaimCreditPackageValidator(), quotaService);

        var result = await handler.HandleAsync(
            new ClaimCreditPackageCommand(Guid.NewGuid(), "invalid_package"),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(Mercora.Domain.Common.ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Fails_when_organization_id_is_empty()
    {
        var quotaService = new FakeQuotaService();
        var handler = new ClaimCreditPackageHandler(new ClaimCreditPackageValidator(), quotaService);

        var result = await handler.HandleAsync(
            new ClaimCreditPackageCommand(Guid.Empty, "starter_10k"),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(Mercora.Domain.Common.ErrorCodes.Invalid);
    }
}
