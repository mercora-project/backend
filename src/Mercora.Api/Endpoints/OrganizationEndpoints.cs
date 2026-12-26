using System.Security.Claims;
using Mercora.Api.Extensions;
using Mercora.Application.Organizations;
using Mercora.Domain.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace Mercora.Api.Endpoints;

public static class OrganizationEndpoints
{
    public static IEndpointRouteBuilder MapOrganizationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/organization")
            .WithTags("Organization")
            .RequireAuthorization(new AuthorizeAttribute
            {
                AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme
            });

        group.MapGet("/", async Task<IResult> (
            ClaimsPrincipal user,
            OrganizationHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            var role = user.FindFirstValue(ClaimTypes.Role) ?? UserRole.Member.ToString();
            var result = await handlers.GetMyOrganizationAsync(orgId, role, ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : result.Error.ToResult();
        });

        group.MapGet("/api-keys", async Task<IResult> (
            ClaimsPrincipal user,
            OrganizationHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            var keys = await handlers.ListApiKeysAsync(orgId, ct);
            return TypedResults.Ok(keys);
        });

        group.MapPost("/api-keys", async Task<IResult> (
            ClaimsPrincipal user,
            CreateApiKeyRequest request,
            OrganizationHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            if (!IsOwnerOrAdmin(user))
            {
                return TypedResults.Forbid();
            }

            var result = await handlers.CreateApiKeyAsync(orgId, request.Name, ct);
            return result.IsSuccess
                ? TypedResults.Created($"/api/v1/organization/api-keys/{result.Value.Id}", result.Value)
                : result.Error.ToResult();
        });

        group.MapDelete("/api-keys/{id:guid}", async Task<IResult> (
            Guid id,
            ClaimsPrincipal user,
            OrganizationHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            if (!IsOwnerOrAdmin(user))
            {
                return TypedResults.Forbid();
            }

            var result = await handlers.RevokeApiKeyAsync(orgId, id, ct);
            return result.IsSuccess
                ? TypedResults.NoContent()
                : result.Error.ToResult();
        });

        group.MapPost("/api-keys/{id:guid}/rotate", async Task<IResult> (
            Guid id,
            ClaimsPrincipal user,
            OrganizationHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            if (!IsOwnerOrAdmin(user))
            {
                return TypedResults.Forbid();
            }

            var result = await handlers.RotateApiKeyAsync(orgId, id, ct);
            return result.IsSuccess
                ? TypedResults.Created($"/api/v1/organization/api-keys/{result.Value.Id}", result.Value)
                : result.Error.ToResult();
        });

        group.MapGet("/usage", async Task<IResult> (
            ClaimsPrincipal user,
            int? page,
            int? pageSize,
            OrganizationHandlers handlers,
            CancellationToken ct) =>
        {
            if (!TryGetOrganizationId(user, out var orgId))
            {
                return TypedResults.Unauthorized();
            }

            var result = await handlers.GetCreditUsageAsync(orgId, page ?? 1, pageSize ?? 25, ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : result.Error.ToResult();
        });

        return app;
    }

    private static bool TryGetOrganizationId(ClaimsPrincipal user, out Guid organizationId)
    {
        var claim = user.FindFirst("organization_id");
        return Guid.TryParse(claim?.Value, out organizationId) && organizationId != Guid.Empty;
    }

    private static bool IsOwnerOrAdmin(ClaimsPrincipal user)
        => user.IsInRole(UserRole.Owner.ToString()) || user.IsInRole(UserRole.Admin.ToString());
}

public sealed record CreateApiKeyRequest(string? Name);
