using System.Security.Claims;
using Mercora.Api.Authentication;
using Mercora.Api.Filters;
using Mercora.Application.Billing;
using Mercora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Api.Endpoints;

public static class CreditEndpoints
{
    public static IEndpointRouteBuilder MapCreditEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/credits")
            .WithTags("Credits");

        group.MapGet("/plans", () => Results.Ok(BillingPlans.All.Select(p => new
        {
            packageId = p.Id,
            name = p.Name,
            credits = p.Credits,
            priceAed = p.PriceAed,
            originalPriceAed = p.OriginalPriceAed,
            description = p.Description,
            isFreePromo = p.IsFreePromo
        })))
        .AllowAnonymous();

        var authGroup = group
            .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = ApiKeyAuthenticationDefaults.AuthenticationScheme });

        authGroup.MapGet("/balance", async (
            ClaimsPrincipal user,
            AppDbContext dbContext,
            CancellationToken ct) =>
        {
            var orgIdClaim = user.FindFirst("organization_id");
            if (orgIdClaim is null || !Guid.TryParse(orgIdClaim.Value, out var orgId))
            {
                return Results.Unauthorized();
            }

            var org = await dbContext.Organizations
                .AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == orgId, ct);

            if (org is null)
            {
                return Results.NotFound();
            }

            return Results.Ok(new
            {
                organizationId = org.Id,
                name = org.Name,
                creditBalance = org.CreditBalance,
                tier = org.Tier.ToString()
            });
        });

        authGroup.MapPost("/packages/claim", async (
            ClaimsPrincipal user,
            ClaimCreditPackageRequest request,
            ClaimCreditPackageHandler handler,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var orgIdClaim = user.FindFirst("organization_id");
            if (orgIdClaim is null || !Guid.TryParse(orgIdClaim.Value, out var orgId))
            {
                return Results.Unauthorized();
            }

            string? idempotencyKey = null;
            if (httpContext.Request.Headers.TryGetValue("Idempotency-Key", out var idempHeader))
            {
                idempotencyKey = idempHeader.ToString();
            }

            var command = new ClaimCreditPackageCommand(orgId, request.PackageId, idempotencyKey);
            var result = await handler.HandleAsync(command, ct);

            return result.IsSuccess
                ? Results.Ok(result.Value)
                : Results.BadRequest(new { error = result.Error.Message });
        });

        authGroup.MapPost("/test-consume", () => Results.Ok(new { message = "Quota consumed successfully." }))
            .AddEndpointFilter<QuotaDeductionFilter>();

        return app;
    }
}

public sealed record ClaimCreditPackageRequest(string PackageId);
