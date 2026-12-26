using System.Text.Json;
using Mercora.Application.Abstractions;
using Mercora.Application.Admin;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Persistence.Services;

public sealed class CanonicalProductMergeService(AppDbContext dbContext) : ICanonicalProductMergeService
{
    public async Task<Result<MergeCanonicalProductsResponse>> MergeAsync(
        MergeCanonicalProductsCommand command,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var utcNow = now.ToUniversalTime();

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var source = await dbContext.CanonicalProducts
            .FirstOrDefaultAsync(p => p.Id == command.SourceCanonicalProductId, cancellationToken);
        if (source is null)
        {
            return Result.Fail<MergeCanonicalProductsResponse>(Error.NotFound("Source canonical product not found."));
        }

        var target = await dbContext.CanonicalProducts
            .FirstOrDefaultAsync(p => p.Id == command.TargetCanonicalProductId, cancellationToken);
        if (target is null)
        {
            return Result.Fail<MergeCanonicalProductsResponse>(Error.NotFound("Target canonical product not found."));
        }

        if (source.Status != CanonicalProductStatus.Active)
        {
            return Result.Fail<MergeCanonicalProductsResponse>(Error.Invalid("Source canonical product must be active."));
        }

        if (target.Status != CanonicalProductStatus.Active)
        {
            return Result.Fail<MergeCanonicalProductsResponse>(Error.Invalid("Target canonical product must be active."));
        }

        var movedListingIds = await dbContext.StoreListings
            .AsNoTracking()
            .Where(l => l.CanonicalProductId == source.Id)
            .Select(l => l.Id)
            .ToListAsync(cancellationToken);

        if (movedListingIds.Count > 0)
        {
            await dbContext.StoreListings
                .Where(l => l.CanonicalProductId == source.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(l => l.CanonicalProductId, target.Id)
                    .SetProperty(l => l.UpdatedAt, utcNow),
                    cancellationToken);

            var movedIdSet = movedListingIds.ToHashSet();
            foreach (var entry in dbContext.ChangeTracker.Entries<StoreListing>().ToList())
            {
                if (movedIdSet.Contains(entry.Entity.Id) || entry.Entity.CanonicalProductId == source.Id)
                {
                    entry.State = EntityState.Detached;
                }
            }
        }

        var targetIdentifierKeys = (await dbContext.CanonicalProductIdentifiers
            .AsNoTracking()
            .Where(i => i.CanonicalProductId == target.Id)
            .Select(i => new { i.IdentifierType, i.NormalizedValue })
            .ToListAsync(cancellationToken))
            .Select(x => (x.IdentifierType, x.NormalizedValue))
            .ToHashSet();

        var sourceIdentifiers = await dbContext.CanonicalProductIdentifiers
            .Where(i => i.CanonicalProductId == source.Id)
            .ToListAsync(cancellationToken);

        var absorbedCount = 0;
        foreach (var identifier in sourceIdentifiers)
        {
            var key = (identifier.IdentifierType, identifier.NormalizedValue);
            if (targetIdentifierKeys.Contains(key))
            {
                dbContext.CanonicalProductIdentifiers.Remove(identifier);
            }
            else
            {
                identifier.ReassignTo(target.Id);
                targetIdentifierKeys.Add(key);
                absorbedCount++;
            }
        }

        var targetExcludedListingIds = (await dbContext.ListingMatchExclusions
            .AsNoTracking()
            .Where(e => e.CanonicalProductId == target.Id)
            .Select(e => e.StoreListingId)
            .ToListAsync(cancellationToken))
            .ToHashSet();

        var sourceExclusions = await dbContext.ListingMatchExclusions
            .Where(e => e.CanonicalProductId == source.Id)
            .ToListAsync(cancellationToken);

        foreach (var exclusion in sourceExclusions)
        {
            dbContext.ListingMatchExclusions.Remove(exclusion);
            if (!targetExcludedListingIds.Contains(exclusion.StoreListingId))
            {
                var replacement = ListingMatchExclusion.Create(
                    exclusion.StoreListingId,
                    target.Id,
                    exclusion.Reason,
                    utcNow);

                if (replacement.IsSuccess)
                {
                    await dbContext.ListingMatchExclusions.AddAsync(replacement.Value, cancellationToken);
                    targetExcludedListingIds.Add(exclusion.StoreListingId);
                }
            }
        }

        source.MarkMergedInto(target.Id, utcNow);

        var mergeRecordResult = CanonicalProductMerge.Create(
            source.Id,
            target.Id,
            JsonSerializer.Serialize(movedListingIds),
            command.Reason,
            command.MergedBy,
            utcNow);

        if (mergeRecordResult.IsFailure)
        {
            return Result.Fail<MergeCanonicalProductsResponse>(mergeRecordResult.Error);
        }

        await dbContext.CanonicalProductMerges.AddAsync(mergeRecordResult.Value, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Ok(new MergeCanonicalProductsResponse(
            mergeRecordResult.Value.Id,
            source.Id,
            target.Id,
            movedListingIds.Count,
            absorbedCount,
            utcNow));
    }

    public async Task<bool> AddExclusionIfMissingAsync(
        Guid storeListingId,
        Guid canonicalProductId,
        string? reason,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var exists = await dbContext.ListingMatchExclusions
            .AsNoTracking()
            .AnyAsync(e => e.StoreListingId == storeListingId && e.CanonicalProductId == canonicalProductId, cancellationToken);

        if (exists)
        {
            return false;
        }

        var exclusion = ListingMatchExclusion.Create(storeListingId, canonicalProductId, reason, now.ToUniversalTime());
        if (exclusion.IsFailure)
        {
            return false;
        }

        await dbContext.ListingMatchExclusions.AddAsync(exclusion.Value, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }
}
