using Mercora.Application.Abstractions;

namespace Mercora.Api.Filters;

public sealed class QuotaDeductionFilter(IQuotaService quotaService) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        var user = httpContext.User;

        var orgIdClaim = user.FindFirst("organization_id");
        if (orgIdClaim is null || !Guid.TryParse(orgIdClaim.Value, out var orgId))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "Missing or invalid organization identity.");
        }

        string? idempotencyKey = null;
        if (httpContext.Request.Headers.TryGetValue("Idempotency-Key", out var idempHeader))
        {
            idempotencyKey = idempHeader.ToString();
        }

        var deduction = await quotaService.DeductCreditsAsync(
            orgId,
            amount: 1,
            idempotencyKey: string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey,
            metadataJson: null,
            httpContext.RequestAborted);

        if (!deduction.IsSuccess)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status402PaymentRequired,
                title: "Payment Required",
                detail: deduction.ErrorMessage ?? "Credit quota exhausted. Please recharge your account balance.");
        }

        httpContext.Response.Headers["X-Credits-Remaining"] = deduction.RemainingCredits.ToString();

        return await next(context);
    }
}
