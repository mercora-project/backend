using System.Security.Claims;
using Mercora.Api.Extensions;
using Mercora.Application.Abstractions;
using Mercora.Application.Admin;
using Mercora.Application.Crawling;
using Mercora.Domain.Common;
using Mercora.Domain.Enums;

namespace Mercora.Api.Endpoints;

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin")
            .WithTags("Admin")
            .RequireAuthorization("AdminAccess");

        group.MapGet("/stores", async Task<IResult> (
            IStoreRepository storeRepository,
            IStoreListingRepository listingRepository,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var now = timeProvider.GetUtcNow().ToUniversalTime();
            var stores = await storeRepository.GetAllIncludingInactiveAsync(ct);
            var cutoffs = stores.ToDictionary(s => s.Id, s => now - TimeSpan.FromMinutes(s.RefreshIntervalMinutes));
            var health = await listingRepository.GetListingHealthByStoreAsync(cutoffs, ct);

            var response = stores.Select(s =>
            {
                health.TryGetValue(s.Id, out var stats);
                return new AdminStoreDto(
                    s.Id,
                    s.Name,
                    s.Domain,
                    s.CountryCode,
                    s.Currency,
                    s.CrawlerKey,
                    s.DiscoveryIntervalHours,
                    s.RefreshIntervalMinutes,
                    s.LastDiscoveryTriggeredAt,
                    s.LastRefreshDispatchedAt,
                    s.IsActive,
                    stats.TotalListings,
                    stats.StaleListings);
            }).ToList();

            return TypedResults.Ok(response);
        });

        group.MapPatch("/stores/{id:guid}/schedule", async Task<IResult> (
            Guid id,
            UpdateStoreScheduleRequest request,
            IStoreRepository storeRepository,
            IStoreListingRepository listingRepository,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            var store = await storeRepository.GetByIdTrackedAsync(id, ct);
            if (store is null)
            {
                return TypedResults.NotFound();
            }

            var now = timeProvider.GetUtcNow().ToUniversalTime();
            var updateResult = store.UpdateSchedule(request.DiscoveryIntervalHours, request.RefreshIntervalMinutes, now);
            if (updateResult.IsFailure)
            {
                return updateResult.Error.ToResult();
            }

            if (request.IsActive.HasValue)
            {
                if (request.IsActive.Value)
                {
                    store.Activate(now);
                }
                else
                {
                    store.Deactivate(now);
                }
            }

            await storeRepository.SaveChangesAsync(ct);

            var cutoffs = new Dictionary<Guid, DateTimeOffset>
            {
                [store.Id] = now - TimeSpan.FromMinutes(store.RefreshIntervalMinutes)
            };
            var health = await listingRepository.GetListingHealthByStoreAsync(cutoffs, ct);
            health.TryGetValue(store.Id, out var stats);

            return TypedResults.Ok(new AdminStoreDto(
                store.Id,
                store.Name,
                store.Domain,
                store.CountryCode,
                store.Currency,
                store.CrawlerKey,
                store.DiscoveryIntervalHours,
                store.RefreshIntervalMinutes,
                store.LastDiscoveryTriggeredAt,
                store.LastRefreshDispatchedAt,
                store.IsActive,
                stats.TotalListings,
                stats.StaleListings));
        });

        group.MapPost("/crawlers/trigger-discovery", async Task<IResult> (
            TriggerDiscoveryRequest? request,
            CrawlerDispatchService dispatchService,
            CancellationToken ct) =>
        {
            var dispatched = await dispatchService.TriggerDiscoveryAsync(
                request?.StoreId,
                request?.CrawlerKey,
                triggeredBy: "admin",
                ct);

            return TypedResults.Ok(new { dispatched });
        });

        group.MapPost("/crawlers/trigger-refresh", async Task<IResult> (
            TriggerRefreshRequest? request,
            CrawlerDispatchService dispatchService,
            CancellationToken ct) =>
        {
            var dispatched = await dispatchService.TriggerRefreshAsync(
                request?.StoreId,
                request?.CrawlerKey,
                request?.MaxItemsPerStore,
                request?.ForceIgnoreInterval ?? false,
                triggeredBy: "admin",
                ct);

            return TypedResults.Ok(new { dispatched });
        });

        group.MapGet("/queues/status", async Task<IResult> (
            IStoreRepository storeRepository,
            IStoreListingRepository listingRepository,
            ICrawlerDispatchQueue dispatchQueue,
            CancellationToken ct) =>
        {
            var stores = await storeRepository.GetAllIncludingInactiveAsync(ct);
            var crawlerKeys = stores
                .Select(s => s.CrawlerKey)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var (pendingCount, manualReviewCount) = await listingRepository.GetMatchStatusCountsAsync(ct);
            var status = await dispatchQueue.GetQueueStatusAsync(crawlerKeys, pendingCount, manualReviewCount, ct);

            return TypedResults.Ok(status);
        });

        group.MapGet("/queues/dlq", async Task<IResult> (
            int? limit,
            ICrawlerDispatchQueue dispatchQueue,
            CancellationToken ct) =>
        {
            var items = await dispatchQueue.PeekDeadLetterAsync(limit ?? 50, ct);
            return TypedResults.Ok(items);
        });

        group.MapPost("/queues/dlq/replay", async Task<IResult> (
            int? limit,
            ICrawlerDispatchQueue dispatchQueue,
            CancellationToken ct) =>
        {
            var replayed = await dispatchQueue.ReplayDeadLetterAsync(limit ?? 50, ct);
            return TypedResults.Ok(new { replayed });
        });

        group.MapPost("/products/merge", async Task<IResult> (
            ClaimsPrincipal user,
            MergeCanonicalProductsRequest request,
            MergeCanonicalProductsHandler handler,
            CancellationToken ct) =>
        {
            var mergedBy = !string.IsNullOrWhiteSpace(request.MergedBy)
                ? request.MergedBy.Trim()
                : user.FindFirstValue(ClaimTypes.Email)
                    ?? user.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? "internal-key";

            var command = new MergeCanonicalProductsCommand(
                request.SourceCanonicalProductId,
                request.TargetCanonicalProductId,
                request.Reason,
                mergedBy);

            var result = await handler.HandleAsync(command, ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : result.Error.ToResult();
        });

        group.MapPatch("/users/{id:long}/role", async Task<IResult> (
            long id,
            UpdateUserRoleRequest request,
            IUserRepository userRepository,
            TimeProvider timeProvider,
            CancellationToken ct) =>
        {
            if (!Enum.IsDefined(request.Role))
            {
                return Error.Invalid("Invalid user role.").ToResult();
            }

            var targetUser = await userRepository.GetByIdAsync(id, ct);
            if (targetUser is null)
            {
                return TypedResults.NotFound();
            }

            var now = timeProvider.GetUtcNow().ToUniversalTime();
            targetUser.SetRole(request.Role, now);
            await userRepository.SaveChangesAsync(ct);

            return TypedResults.Ok(new AdminUserRoleDto(
                targetUser.Id,
                targetUser.Email,
                targetUser.OrganizationId,
                targetUser.Role.ToString(),
                targetUser.UpdatedAt));
        });

        group.MapPost("/listings/{id:guid}/exclude", async Task<IResult> (
            Guid id,
            ExcludeListingMatchRequest request,
            ExcludeListingMatchHandler handler,
            CancellationToken ct) =>
        {
            var command = new ExcludeListingMatchCommand(id, request.CanonicalProductId, request.Reason);
            var result = await handler.HandleAsync(command, ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : result.Error.ToResult();
        });

        group.MapGet("/listings/review-queue", async Task<IResult> (
            int? page,
            int? pageSize,
            IStoreListingRepository listingRepository,
            CancellationToken ct) =>
        {
            var safePage = page is < 1 or null ? 1 : page.Value;
            var safeSize = pageSize is < 1 or > 100 or null ? 20 : pageSize.Value;
            var (_, totalReviewCount) = await listingRepository.GetMatchStatusCountsAsync(ct);
            var listings = await listingRepository.GetListingsByMatchStatusAsync(
                MatchStatus.ManualReview,
                safePage,
                safeSize,
                ct);

            var items = listings.Select(l => new ReviewQueueListingDto(
                l.Id,
                l.StoreId,
                l.StoreSku,
                l.RawTitle,
                l.RawBrand,
                l.CurrentPrice,
                l.Currency,
                l.MatchConfidence,
                l.MatchAlgorithm?.ToString(),
                l.LastCrawledAt)).ToList();

            return TypedResults.Ok(new ReviewQueueResponse(safePage, safeSize, totalReviewCount, items));
        });

        return app;
    }
}

public sealed record AdminStoreDto(
    Guid Id,
    string Name,
    string Domain,
    string CountryCode,
    string Currency,
    string CrawlerKey,
    int DiscoveryIntervalHours,
    int RefreshIntervalMinutes,
    DateTimeOffset? LastDiscoveryTriggeredAt,
    DateTimeOffset? LastRefreshDispatchedAt,
    bool IsActive,
    int TotalListings,
    int StaleListings);

public sealed record UpdateStoreScheduleRequest(
    int DiscoveryIntervalHours,
    int RefreshIntervalMinutes,
    bool? IsActive = null);

public sealed record TriggerDiscoveryRequest(
    Guid? StoreId = null,
    string? CrawlerKey = null);

public sealed record TriggerRefreshRequest(
    Guid? StoreId = null,
    string? CrawlerKey = null,
    int? MaxItemsPerStore = null,
    bool ForceIgnoreInterval = false);

public sealed record MergeCanonicalProductsRequest(
    Guid SourceCanonicalProductId,
    Guid TargetCanonicalProductId,
    string? Reason,
    string? MergedBy = null);

public sealed record UpdateUserRoleRequest(UserRole Role);

public sealed record AdminUserRoleDto(
    long Id,
    string Email,
    Guid? OrganizationId,
    string Role,
    DateTimeOffset UpdatedAt);

public sealed record ExcludeListingMatchRequest(
    Guid CanonicalProductId,
    string? Reason = null);

public sealed record ReviewQueueListingDto(
    Guid Id,
    Guid StoreId,
    string StoreSku,
    string RawTitle,
    string? RawBrand,
    decimal? CurrentPrice,
    string Currency,
    decimal? MatchConfidence,
    string? MatchAlgorithm,
    DateTimeOffset LastCrawledAt);

public sealed record ReviewQueueResponse(
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<ReviewQueueListingDto> Items);
