using Mercora.Api.Authentication;
using Mercora.Api.Filters;
using Mercora.Application.Abstractions;
using Mercora.Application.Exports;
using Mercora.Application.Market;
using Microsoft.AspNetCore.Authorization;

namespace Mercora.Api.Endpoints;

public static class ExportEndpoints
{
    public static IEndpointRouteBuilder MapExportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/exports")
            .WithTags("Data Exports")
            .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = ApiKeyAuthenticationDefaults.AuthenticationScheme })
            .RequireRateLimiting("b2b-api")
            .AddEndpointFilter<QuotaDeductionFilter>();

        group.MapGet("/catalog", async Task<IResult> (
            HttpContext httpContext,
            string? format,
            string? country,
            string? brand,
            string? category,
            string? currency,
            bool? inStockOnly,
            int? limit,
            IDataExportService exportService,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var normalizedFormat = string.IsNullOrWhiteSpace(format) ? "csv" : format.Trim().ToLowerInvariant();
            if (normalizedFormat is not ("csv" or "ndjson"))
            {
                return TypedResults.BadRequest(new { error = "Format must be 'csv' or 'ndjson'." });
            }

            var dateStamp = timeProvider.GetUtcNow().ToUniversalTime().ToString("yyyyMMdd");
            httpContext.Response.ContentType = normalizedFormat == "ndjson"
                ? "application/x-ndjson; charset=utf-8"
                : "text/csv; charset=utf-8";
            httpContext.Response.Headers.ContentDisposition = $"attachment; filename=\"mercora-catalog-{dateStamp}.{normalizedFormat}\"";

            var query = new CatalogExportQuery(
                normalizedFormat,
                country,
                brand,
                category,
                currency ?? "AED",
                inStockOnly ?? false,
                limit ?? 10000);

            await exportService.WriteCatalogExportAsync(query, httpContext.Response.Body, ct);
            return Results.Empty;
        });

        group.MapGet("/changes", async Task<IResult> (
            HttpContext httpContext,
            string? format,
            DateTimeOffset? since,
            string? eventType,
            string? country,
            string? brand,
            string? currency,
            int? limit,
            IDataExportService exportService,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var normalizedFormat = string.IsNullOrWhiteSpace(format) ? "csv" : format.Trim().ToLowerInvariant();
            if (normalizedFormat is not ("csv" or "ndjson"))
            {
                return TypedResults.BadRequest(new { error = "Format must be 'csv' or 'ndjson'." });
            }

            if (!MarketEventClassifier.IsValidEventType(eventType))
            {
                return TypedResults.BadRequest(new { error = "Invalid eventType. Allowed values: price_drop, price_increase, out_of_stock, restock, buybox_change." });
            }

            var dateStamp = timeProvider.GetUtcNow().ToUniversalTime().ToString("yyyyMMdd");
            httpContext.Response.ContentType = normalizedFormat == "ndjson"
                ? "application/x-ndjson; charset=utf-8"
                : "text/csv; charset=utf-8";
            httpContext.Response.Headers.ContentDisposition = $"attachment; filename=\"mercora-changes-{dateStamp}.{normalizedFormat}\"";

            var query = new MarketChangesExportQuery(
                normalizedFormat,
                since,
                eventType,
                country,
                brand,
                currency ?? "AED",
                limit ?? 10000);

            await exportService.WriteMarketChangesExportAsync(query, httpContext.Response.Body, ct);
            return Results.Empty;
        });

        return app;
    }
}
