using Mercora.Api.Authentication;
using Mercora.Api.Extensions;
using Mercora.Api.Filters;
using Mercora.Application.Abstractions;
using Mercora.Application.Catalog.GetCanonicalProduct;
using Mercora.Application.Catalog.IngestStoreListing;
using Mercora.Application.Catalog.ResolveListingMatch;
using Microsoft.AspNetCore.Authorization;

namespace Mercora.Api.Endpoints;

public static class CatalogEndpoints
{
    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1").WithTags("Catalog");

        group.MapGet("/stores", async Task<IResult> (
            IStoreRepository repository,
            CancellationToken ct) =>
        {
            var stores = await repository.GetAllAsync(ct);
            var dtos = stores.Where(s => s.IsActive).Select(s => new StoreSummaryDto(
                s.Id,
                s.Name,
                s.Domain,
                s.CountryCode,
                s.Currency,
                s.IsActive));
            return TypedResults.Ok(dtos);
        }).AllowAnonymous();

        var productsGroup = group.MapGroup("/products")
            .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = ApiKeyAuthenticationDefaults.AuthenticationScheme })
            .RequireRateLimiting("b2b-api")
            .AddEndpointFilter<QuotaDeductionFilter>();

        productsGroup.MapGet("/search", async Task<IResult> (
            string? q,
            string? brand,
            string? category,
            string? currency,
            string? country,
            int? page,
            int? pageSize,
            Mercora.Application.Catalog.SearchProducts.SearchProductsHandler handler,
            CancellationToken ct) =>
        {
            var query = new Mercora.Application.Catalog.SearchProducts.SearchProductsQuery(q, brand, category, page ?? 1, pageSize ?? 20, currency ?? "AED", country);
            var result = await handler.HandleAsync(query, ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : result.Error.ToResult();
        });

        productsGroup.MapGet("/{id:guid}", async Task<IResult> (
            Guid id,
            string? currency,
            string? country,
            GetCanonicalProductByIdHandler handler,
            CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(new GetCanonicalProductByIdQuery(id, currency ?? "AED", country), ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : result.Error.ToResult();
        });

        productsGroup.MapGet("/{id:guid}/price-history", async Task<IResult> (
            Guid id,
            string? currency,
            string? country,
            Mercora.Application.Catalog.GetProductPriceHistory.GetProductPriceHistoryHandler handler,
            CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(new Mercora.Application.Catalog.GetProductPriceHistory.GetProductPriceHistoryQuery(id, currency ?? "AED", country), ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : result.Error.ToResult();
        });

        var listingsGroup = group.MapGroup("/listings")
            .AddEndpointFilter<InternalApiKeyFilter>();

        listingsGroup.MapPost("/ingest-batch", async Task<IResult> (
            IReadOnlyList<Mercora.Application.Ingestion.ScrapedListingRecord> batch,
            IListingIngestionQueue queue,
            CancellationToken ct) =>
        {
            await queue.EnqueueBatchAsync(batch, ct);
            return TypedResults.Accepted(string.Empty, new { enqueued = batch.Count });
        });

        listingsGroup.MapPost("/ingest", async Task<IResult> (
            IngestStoreListingCommand command,
            IngestStoreListingHandler handler,
            CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(command, ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : result.Error.ToResult();
        });

        listingsGroup.MapPost("/{id:guid}/resolve", async Task<IResult> (
            Guid id,
            ResolveListingMatchRequest request,
            ResolveListingMatchHandler handler,
            IProductIndexService indexService,
            CancellationToken ct) =>
        {
            var command = new ResolveListingMatchCommand(id, request.EanOrUpc, request.Model, request.Mpn, request.CategoryPath);
            var result = await handler.HandleAsync(command, ct);
            if (result.IsSuccess && result.Value.CanonicalProductId.HasValue)
            {
                await indexService.SyncProductsByIdsAsync([result.Value.CanonicalProductId.Value], ct);
            }

            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : result.Error.ToResult();
        });

        listingsGroup.MapGet("/{id:guid}", async Task<IResult> (
            Guid id,
            IStoreListingRepository repository,
            CancellationToken ct) =>
        {
            var listing = await repository.GetByIdAsync(id, ct);
            if (listing is null)
            {
                return TypedResults.NotFound();
            }

            var currentPeriod = await repository.GetCurrentPricePeriodAsync(id, ct);

            return TypedResults.Ok(new StoreListingDetailResponse(
                listing.Id,
                listing.StoreId,
                listing.StoreSku,
                listing.Url,
                listing.RawTitle,
                listing.RawBrand,
                listing.Currency,
                listing.CurrentPrice,
                listing.OriginalPrice,
                listing.CurrentPriceUsd,
                listing.OriginalPriceUsd,
                listing.CurrentPriceAed,
                listing.OriginalPriceAed,
                listing.InStock,
                listing.SellerName,
                listing.IsPrimeOrExpress,
                listing.CanonicalProductId,
                listing.MatchStatus.ToString(),
                listing.MatchConfidence,
                listing.MatchAlgorithm?.ToString(),
                listing.RawAttributesJson,
                listing.LastCrawledAt,
                currentPeriod is null ? null : new ListingCurrentPricePeriodDto(
                    currentPeriod.Id,
                    currentPeriod.Currency,
                    currentPeriod.Price,
                    currentPeriod.OriginalPrice,
                    currentPeriod.PriceUsd,
                    currentPeriod.OriginalPriceUsd,
                    currentPeriod.FxRateUsed,
                    currentPeriod.PriceAed,
                    currentPeriod.OriginalPriceAed,
                    currentPeriod.DiscountPercent,
                    currentPeriod.StartedAt,
                    currentPeriod.LastConfirmedAt,
                    currentPeriod.PreviousPrice,
                    currentPeriod.PreviousPriceUsd,
                    currentPeriod.PreviousPriceAed,
                    currentPeriod.PriceChangePercent)));
        });

        return app;
    }
}

public sealed record ResolveListingMatchRequest(string? EanOrUpc, string? Model, string? Mpn, string? CategoryPath = null);

public sealed record StoreListingDetailResponse(
    Guid Id,
    Guid StoreId,
    string StoreSku,
    string Url,
    string RawTitle,
    string? RawBrand,
    string Currency,
    decimal? CurrentPrice,
    decimal? OriginalPrice,
    decimal? CurrentPriceUsd,
    decimal? OriginalPriceUsd,
    decimal? CurrentPriceAed,
    decimal? OriginalPriceAed,
    bool InStock,
    string? SellerName,
    bool IsPrimeOrExpress,
    Guid? CanonicalProductId,
    string MatchStatus,
    decimal? MatchConfidence,
    string? MatchAlgorithm,
    string RawAttributesJson,
    DateTimeOffset LastCrawledAt,
    ListingCurrentPricePeriodDto? CurrentPricePeriod);

public sealed record ListingCurrentPricePeriodDto(
    long Id,
    string Currency,
    decimal? Price,
    decimal? OriginalPrice,
    decimal? PriceUsd,
    decimal? OriginalPriceUsd,
    decimal? FxRateUsed,
    decimal? PriceAed,
    decimal? OriginalPriceAed,
    decimal? DiscountPercent,
    DateTimeOffset StartedAt,
    DateTimeOffset LastConfirmedAt,
    decimal? PreviousPrice,
    decimal? PreviousPriceUsd,
    decimal? PreviousPriceAed,
    decimal? PriceChangePercent);

public sealed record StoreSummaryDto(
    Guid Id,
    string Name,
    string Domain,
    string CountryCode,
    string Currency,
    bool IsActive);

