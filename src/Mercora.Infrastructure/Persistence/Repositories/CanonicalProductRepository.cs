using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Persistence.Repositories;

public sealed class CanonicalProductRepository(AppDbContext dbContext) : ICanonicalProductRepository
{
    public Task<CanonicalProduct?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.CanonicalProducts.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<CanonicalProduct?> GetActiveByIdResolvingMergeAsync(Guid id, CancellationToken cancellationToken)
    {
        var currentId = id;
        var visited = new HashSet<Guid>();

        for (var hop = 0; hop <= 5; hop++)
        {
            if (!visited.Add(currentId))
            {
                return null;
            }

            var product = await dbContext.CanonicalProducts.FirstOrDefaultAsync(p => p.Id == currentId, cancellationToken);
            if (product is null || product.Status == CanonicalProductStatus.Archived)
            {
                return null;
            }

            if (product.Status == CanonicalProductStatus.Active)
            {
                return product;
            }

            if (product.Status == CanonicalProductStatus.Merged && product.MergedIntoId.HasValue)
            {
                currentId = product.MergedIntoId.Value;
                continue;
            }

            return null;
        }

        return null;
    }

    public Task<CanonicalProduct?> GetByEanOrUpcAsync(string eanOrUpc, CancellationToken cancellationToken)
        => dbContext.CanonicalProducts.FirstOrDefaultAsync(
            p => p.Status == CanonicalProductStatus.Active && p.EanOrUpc == eanOrUpc,
            cancellationToken);

    public Task<CanonicalProduct?> GetByBrandAndModelOrMpnAsync(
        string brand,
        string? model,
        string? mpn,
        CancellationToken cancellationToken)
    {
        var lowerBrand = brand.ToLower();
        var lowerModel = model?.ToLower();
        var lowerMpn = mpn?.ToLower();

        return dbContext.CanonicalProducts.FirstOrDefaultAsync(
            p => p.Status == CanonicalProductStatus.Active &&
                 p.Brand != null && p.Brand.ToLower() == lowerBrand &&
                 ((lowerModel != null && p.Model != null && p.Model.ToLower() == lowerModel) ||
                  (lowerMpn != null && p.Mpn != null && p.Mpn.ToLower() == lowerMpn)),
            cancellationToken);
    }

    public async Task<CanonicalProduct?> FindActiveByIdentifierAsync(
        ProductIdentifierType type,
        string normalizedValue,
        string? normalizedBrand,
        IReadOnlySet<Guid> excludedProductIds,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(normalizedValue))
        {
            return null;
        }

        var query = from i in dbContext.CanonicalProductIdentifiers
                    join p in dbContext.CanonicalProducts on i.CanonicalProductId equals p.Id
                    where p.Status == CanonicalProductStatus.Active && i.IdentifierType == type && i.NormalizedValue == normalizedValue
                    select p;

        if (type != ProductIdentifierType.Gtin)
        {
            if (string.IsNullOrWhiteSpace(normalizedBrand))
            {
                return null;
            }

            var normBrand = normalizedBrand.Trim().ToLowerInvariant();
            query = from i in dbContext.CanonicalProductIdentifiers
                    join p in dbContext.CanonicalProducts on i.CanonicalProductId equals p.Id
                    where p.Status == CanonicalProductStatus.Active
                          && i.IdentifierType == type
                          && i.NormalizedBrand == normBrand
                          && i.NormalizedValue == normalizedValue
                    select p;
        }

        if (excludedProductIds.Count > 0)
        {
            query = query.Where(p => !excludedProductIds.Contains(p.Id));
        }

        return await query.FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<Guid>> GetExcludedCanonicalProductIdsAsync(Guid storeListingId, CancellationToken cancellationToken)
    {
        var ids = await dbContext.ListingMatchExclusions
            .AsNoTracking()
            .Where(e => e.StoreListingId == storeListingId)
            .Select(e => e.CanonicalProductId)
            .ToListAsync(cancellationToken);

        return ids.ToHashSet();
    }

    public async Task AddIdentifiersIfMissingAsync(
        Guid canonicalProductId,
        IReadOnlyList<(ProductIdentifierType Type, string Value, string? Brand)> identifiers,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (identifiers.Count == 0)
        {
            return;
        }

        var candidates = new List<CanonicalProductIdentifier>();
        var seenLocal = new HashSet<(ProductIdentifierType, string)>();

        foreach (var item in identifiers)
        {
            var created = CanonicalProductIdentifier.Create(canonicalProductId, item.Type, item.Value, item.Brand, now);
            if (created.IsFailure)
            {
                continue;
            }

            var entity = created.Value;
            if (!seenLocal.Add((entity.IdentifierType, entity.NormalizedValue)))
            {
                continue;
            }

            candidates.Add(entity);
        }

        if (candidates.Count == 0)
        {
            return;
        }

        var existingForProduct = await dbContext.CanonicalProductIdentifiers
            .AsNoTracking()
            .Where(i => i.CanonicalProductId == canonicalProductId)
            .Select(i => new { i.IdentifierType, i.NormalizedValue })
            .ToListAsync(cancellationToken);

        var existingProductKeys = existingForProduct
            .Select(x => (x.IdentifierType, x.NormalizedValue))
            .ToHashSet();

        var gtinValues = candidates
            .Where(c => c.IdentifierType == ProductIdentifierType.Gtin)
            .Select(c => c.NormalizedValue)
            .Distinct()
            .ToList();

        HashSet<string> existingGlobalGtins = [];
        if (gtinValues.Count > 0)
        {
            var globalGtins = await dbContext.CanonicalProductIdentifiers
                .AsNoTracking()
                .Where(i => i.IdentifierType == ProductIdentifierType.Gtin && gtinValues.Contains(i.NormalizedValue))
                .Select(i => i.NormalizedValue)
                .ToListAsync(cancellationToken);

            existingGlobalGtins = globalGtins.ToHashSet();
        }

        var toAdd = candidates
            .Where(c => !existingProductKeys.Contains((c.IdentifierType, c.NormalizedValue)))
            .Where(c => c.IdentifierType != ProductIdentifierType.Gtin || !existingGlobalGtins.Contains(c.NormalizedValue))
            .ToList();

        if (toAdd.Count > 0)
        {
            await dbContext.CanonicalProductIdentifiers.AddRangeAsync(toAdd, cancellationToken);
        }
    }

    public Task<CanonicalProduct?> GetByMasterSkuAsync(string masterSku, CancellationToken cancellationToken)
        => dbContext.CanonicalProducts.FirstOrDefaultAsync(p => p.MasterSku == masterSku, cancellationToken);

    public async Task AddAsync(CanonicalProduct product, CancellationToken cancellationToken)
        => await dbContext.CanonicalProducts.AddAsync(product, cancellationToken);

    public async Task<IReadOnlyList<StoreListing>> GetListingsForCanonicalProductAsync(
        Guid canonicalProductId,
        CancellationToken cancellationToken)
    {
        var listings = await dbContext.StoreListings
            .AsNoTracking()
            .Where(l => l.CanonicalProductId == canonicalProductId)
            .ToListAsync(cancellationToken);

        return listings;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}
