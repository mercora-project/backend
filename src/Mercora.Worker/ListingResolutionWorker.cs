using System.Collections.Concurrent;
using Mercora.Application.Abstractions;
using Mercora.Application.Catalog.ResolveListingMatch;
using Mercora.Domain.Enums;
using Mercora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mercora.Worker;

public sealed class ListingResolutionWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<ListingResolutionWorker> logger) : BackgroundService
{
    private const int BatchSize = 50;
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan FailureCooldown = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _cooldownUntil = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Listing Resolution Worker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var processedCount = await ProcessNextBatchAsync(stoppingToken);
                if (processedCount < BatchSize)
                {
                    await Task.Delay(IdleDelay, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unexpected error in Listing Resolution Worker loop.");
                await Task.Delay(IdleDelay, stoppingToken);
            }
        }

        logger.LogInformation("Listing Resolution Worker stopping.");
    }

    public async Task<int> ProcessNextBatchAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var cooledDownIds = _cooldownUntil
            .Where(kv => kv.Value > now)
            .Select(kv => kv.Key)
            .ToList();

        foreach (var expired in _cooldownUntil.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList())
        {
            _cooldownUntil.TryRemove(expired, out _);
        }

        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var resolveHandler = scope.ServiceProvider.GetRequiredService<ResolveListingMatchHandler>();
        var indexService = scope.ServiceProvider.GetService<IProductIndexService>();

        var query = dbContext.StoreListings
            .AsNoTracking()
            .Where(l => l.MatchStatus == MatchStatus.Pending);

        if (cooledDownIds.Count > 0)
        {
            query = query.Where(l => !cooledDownIds.Contains(l.Id));
        }

        var pendingIds = await query
            .OrderBy(l => l.CreatedAt)
            .Take(BatchSize)
            .Select(l => l.Id)
            .ToListAsync(cancellationToken);

        if (pendingIds.Count == 0)
        {
            return 0;
        }

        var touchedCanonicalIds = new HashSet<Guid>();

        foreach (var listingId in pendingIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var result = await resolveHandler.HandleAsync(
                    new ResolveListingMatchCommand(listingId),
                    cancellationToken);

                if (result.IsSuccess && result.Value.CanonicalProductId.HasValue)
                {
                    touchedCanonicalIds.Add(result.Value.CanonicalProductId.Value);
                }
                else if (result.IsFailure)
                {
                    _cooldownUntil[listingId] = timeProvider.GetUtcNow().Add(FailureCooldown);
                    logger.LogWarning(
                        "Resolution returned failure for listing {ListingId} ({ErrorCode}: {ErrorMessage}); cooling down for {Minutes} minutes.",
                        listingId,
                        result.Error.Code,
                        result.Error.Message,
                        FailureCooldown.TotalMinutes);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _cooldownUntil[listingId] = timeProvider.GetUtcNow().Add(FailureCooldown);
                logger.LogWarning(ex, "Failed to resolve pending listing {ListingId}; cooling down for {Minutes} minutes.", listingId, FailureCooldown.TotalMinutes);
            }
        }

        if (touchedCanonicalIds.Count > 0 && indexService is not null)
        {
            try
            {
                await indexService.SyncProductsByIdsAsync(touchedCanonicalIds, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to bulk sync {Count} canonical products after resolution batch.", touchedCanonicalIds.Count);
            }
        }

        return pendingIds.Count;
    }
}
