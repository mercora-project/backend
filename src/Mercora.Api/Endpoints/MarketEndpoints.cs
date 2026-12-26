using Mercora.Api.Authentication;
using Mercora.Api.Filters;
using Mercora.Application.Abstractions;
using Mercora.Application.Market;
using Microsoft.AspNetCore.Authorization;

namespace Mercora.Api.Endpoints;

public static class MarketEndpoints
{
    public static IEndpointRouteBuilder MapMarketEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/market")
            .WithTags("Market Intelligence")
            .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = ApiKeyAuthenticationDefaults.AuthenticationScheme })
            .RequireRateLimiting("b2b-api")
            .AddEndpointFilter<QuotaDeductionFilter>();

        group.MapGet("/changes", async Task<IResult> (
            string? eventType,
            DateTimeOffset? since,
            string? country,
            Guid? storeId,
            string? brand,
            Guid? canonicalProductId,
            decimal? minDropPercent,
            string? currency,
            int? page,
            int? pageSize,
            IMarketFeedService marketFeedService,
            CancellationToken ct) =>
        {
            if (!MarketEventClassifier.IsValidEventType(eventType))
            {
                return TypedResults.BadRequest(new { error = "Invalid eventType. Allowed values: price_drop, price_increase, out_of_stock, restock, buybox_change." });
            }

            var query = new MarketChangesQuery(
                eventType,
                since,
                country,
                storeId,
                brand,
                canonicalProductId,
                minDropPercent,
                currency ?? "AED",
                page ?? 1,
                pageSize ?? 50);

            var result = await marketFeedService.GetMarketChangesAsync(query, ct);
            return TypedResults.Ok(result);
        });

        group.MapGet("/disparity", async Task<IResult> (
            string? country,
            string? brand,
            string? category,
            int? minStores,
            decimal? minDisparityPercent,
            string? currency,
            int? page,
            int? pageSize,
            IMarketFeedService marketFeedService,
            CancellationToken ct) =>
        {
            var query = new PriceDisparityQuery(
                country,
                brand,
                category,
                minStores ?? 2,
                minDisparityPercent,
                currency ?? "AED",
                page ?? 1,
                pageSize ?? 20);

            var result = await marketFeedService.GetPriceDisparityAsync(query, ct);
            return TypedResults.Ok(result);
        });

        group.MapGet("/buybox-losses", async Task<IResult> (
            string? seller,
            bool? firstPartyLostOnly,
            DateTimeOffset? since,
            string? country,
            Guid? storeId,
            string? brand,
            string? currency,
            int? page,
            int? pageSize,
            IMarketFeedService marketFeedService,
            CancellationToken ct) =>
        {
            var query = new BuyBoxLossesQuery(
                seller,
                firstPartyLostOnly ?? false,
                since,
                country,
                storeId,
                brand,
                currency ?? "AED",
                page ?? 1,
                pageSize ?? 50);

            var result = await marketFeedService.GetBuyBoxLossesAsync(query, ct);
            return TypedResults.Ok(result);
        });

        return app;
    }
}
