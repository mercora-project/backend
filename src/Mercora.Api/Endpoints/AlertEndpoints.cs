using System.Security.Claims;
using Mercora.Api.Authentication;
using Mercora.Api.Extensions;
using Mercora.Api.Filters;
using Mercora.Application.Alerts;
using Mercora.Domain.Enums;
using Microsoft.AspNetCore.Authorization;

namespace Mercora.Api.Endpoints;

public static class AlertEndpoints
{
    public static IEndpointRouteBuilder MapAlertEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/alerts")
            .WithTags("Alerts")
            .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = ApiKeyAuthenticationDefaults.AuthenticationScheme })
            .RequireRateLimiting("b2b-api")
            .AddEndpointFilter<QuotaDeductionFilter>();

        group.MapGet("/rules", async Task<IResult> (
            ClaimsPrincipal user,
            AlertRuleHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            var rules = await handlers.ListRulesAsync(orgId, ct);
            return TypedResults.Ok(rules);
        });

        group.MapPost("/rules", async Task<IResult> (
            ClaimsPrincipal user,
            CreateAlertRuleRequest request,
            AlertRuleHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            var command = new CreateAlertRuleCommand(
                orgId,
                request.Name,
                request.RuleType,
                request.WebhookUrl,
                request.CanonicalProductId,
                request.StoreId,
                request.CountryCode,
                request.Brand,
                request.ThresholdPrice,
                request.ThresholdCurrency,
                request.MinDropPercent,
                request.MonitoredSellerName,
                request.WebhookSecret,
                request.IsActive);

            var result = await handlers.CreateRuleAsync(command, ct);
            return result.IsSuccess
                ? TypedResults.Created($"/api/v1/alerts/rules/{result.Value.Id}", result.Value)
                : result.Error.ToResult();
        });

        group.MapPatch("/rules/{id:guid}", async Task<IResult> (
            Guid id,
            ClaimsPrincipal user,
            UpdateAlertRuleRequest request,
            AlertRuleHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            var command = new UpdateAlertRuleCommand(
                id,
                orgId,
                request.Name,
                request.RuleType,
                request.WebhookUrl,
                request.IsActive,
                request.CanonicalProductId,
                request.StoreId,
                request.CountryCode,
                request.Brand,
                request.ThresholdPrice,
                request.ThresholdCurrency,
                request.MinDropPercent,
                request.MonitoredSellerName,
                request.WebhookSecret,
                request.ClearWebhookSecret);

            var result = await handlers.UpdateRuleAsync(command, ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : result.Error.ToResult();
        });

        group.MapDelete("/rules/{id:guid}", async Task<IResult> (
            Guid id,
            ClaimsPrincipal user,
            AlertRuleHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            var result = await handlers.DeleteRuleAsync(id, orgId, ct);
            return result.IsSuccess
                ? TypedResults.NoContent()
                : result.Error.ToResult();
        });

        group.MapPost("/rules/{id:guid}/test", async Task<IResult> (
            Guid id,
            ClaimsPrincipal user,
            AlertRuleHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            var result = await handlers.TestRuleWebhookAsync(id, orgId, ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : result.Error.ToResult();
        });

        group.MapPost("/deliveries/{id:guid}/retry", async Task<IResult> (
            Guid id,
            ClaimsPrincipal user,
            AlertRuleHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            var result = await handlers.RetryDeliveryAsync(id, orgId, ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : result.Error.ToResult();
        });

        group.MapGet("/deliveries", async Task<IResult> (
            ClaimsPrincipal user,
            Guid? ruleId,
            AlertDeliveryStatus? status,
            int? page,
            int? pageSize,
            AlertRuleHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            var safePage = page is < 1 or null ? 1 : page.Value;
            var safeSize = pageSize is < 1 or > 100 or null ? 50 : pageSize.Value;
            var (items, totalCount) = await handlers.ListDeliveriesAsync(orgId, ruleId, status, safePage, safeSize, ct);

            return TypedResults.Ok(new AlertDeliveriesPageResponse(items, totalCount, safePage, safeSize));
        });

        return app;
    }

    private static bool TryGetOrganizationId(ClaimsPrincipal user, out Guid organizationId)
    {
        var claim = user.FindFirst("organization_id");
        return Guid.TryParse(claim?.Value, out organizationId) && organizationId != Guid.Empty;
    }
}

public sealed record CreateAlertRuleRequest(
    string? Name,
    AlertRuleType RuleType,
    string? WebhookUrl,
    Guid? CanonicalProductId = null,
    Guid? StoreId = null,
    string? CountryCode = null,
    string? Brand = null,
    decimal? ThresholdPrice = null,
    string? ThresholdCurrency = null,
    decimal? MinDropPercent = null,
    string? MonitoredSellerName = null,
    string? WebhookSecret = null,
    bool IsActive = true);

public sealed record UpdateAlertRuleRequest(
    string? Name,
    AlertRuleType RuleType,
    string? WebhookUrl,
    bool IsActive,
    Guid? CanonicalProductId = null,
    Guid? StoreId = null,
    string? CountryCode = null,
    string? Brand = null,
    decimal? ThresholdPrice = null,
    string? ThresholdCurrency = null,
    decimal? MinDropPercent = null,
    string? MonitoredSellerName = null,
    string? WebhookSecret = null,
    bool ClearWebhookSecret = false);

public sealed record AlertDeliveriesPageResponse(
    IReadOnlyList<AlertDeliveryDto> Items,
    long TotalCount,
    int Page,
    int PageSize);
