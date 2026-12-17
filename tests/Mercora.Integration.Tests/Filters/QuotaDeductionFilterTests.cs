using System.Security.Claims;
using Mercora.Api.Filters;
using Mercora.Integration.Tests.Fakes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Shouldly;

namespace Mercora.Integration.Tests.Filters;

public class QuotaDeductionFilterTests
{
    [Fact]
    public async Task Returns_401_when_organization_claim_is_missing()
    {
        var quotaService = new FakeQuotaService();
        var filter = new QuotaDeductionFilter(quotaService);

        var httpContext = new DefaultHttpContext();
        var context = EndpointFilterInvocationContext.Create(httpContext);

        var result = await filter.InvokeAsync(context, _ => ValueTask.FromResult<object?>("ok"));

        result.ShouldBeOfType<ProblemHttpResult>()
            .StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task Deducts_quota_and_sets_remaining_header_on_success()
    {
        var quotaService = new FakeQuotaService { AvailableCredits = 5 };
        var filter = new QuotaDeductionFilter(quotaService);

        var orgId = Guid.NewGuid();
        var httpContext = new DefaultHttpContext();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("organization_id", orgId.ToString())
        ]));
        httpContext.Request.Headers["Idempotency-Key"] = "idemp_test_key";

        var context = EndpointFilterInvocationContext.Create(httpContext);

        var result = await filter.InvokeAsync(context, _ => ValueTask.FromResult<object?>("processed"));

        result.ShouldBe("processed");
        quotaService.AvailableCredits.ShouldBe(4);
        quotaService.LastOrganizationId.ShouldBe(orgId);
        quotaService.LastIdempotencyKey.ShouldBe("idemp_test_key");
        httpContext.Response.Headers["X-Credits-Remaining"].ToString().ShouldBe("4");
    }

    [Fact]
    public async Task Returns_402_when_quota_is_exhausted()
    {
        var quotaService = new FakeQuotaService { AvailableCredits = 0 };
        var filter = new QuotaDeductionFilter(quotaService);

        var httpContext = new DefaultHttpContext();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("organization_id", Guid.NewGuid().ToString())
        ]));

        var context = EndpointFilterInvocationContext.Create(httpContext);

        var result = await filter.InvokeAsync(context, _ => ValueTask.FromResult<object?>("processed"));

        result.ShouldBeOfType<ProblemHttpResult>()
            .StatusCode.ShouldBe(StatusCodes.Status402PaymentRequired);
    }
}
