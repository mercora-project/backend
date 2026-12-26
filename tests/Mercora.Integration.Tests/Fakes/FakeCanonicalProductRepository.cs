using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;

namespace Mercora.Integration.Tests.Fakes;

public sealed class FakeCanonicalProductRepository : ICanonicalProductRepository
{
    public List<CanonicalProduct> Products { get; } = [];
    public List<StoreListing> Listings { get; } = [];
    public List<CanonicalProductIdentifier> Identifiers { get; } = [];
    public List<ListingMatchExclusion> Exclusions { get; } = [];
    public int SaveChangesCallCount { get; private set; }

    public Task<CanonicalProduct?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => Task.FromResult(Products.FirstOrDefault(p => p.Id == id));

    public Task<CanonicalProduct?> GetActiveByIdResolvingMergeAsync(Guid id, CancellationToken cancellationToken)
    {
        var currentId = id;
        var visited = new HashSet<Guid>();

        for (var hop = 0; hop <= 5; hop++)
        {
            if (!visited.Add(currentId))
            {
                return Task.FromResult<CanonicalProduct?>(null);
            }

            var product = Products.FirstOrDefault(p => p.Id == currentId);
            if (product is null || product.Status == CanonicalProductStatus.Archived)
            {
                return Task.FromResult<CanonicalProduct?>(null);
            }

            if (product.Status == CanonicalProductStatus.Active)
            {
                return Task.FromResult<CanonicalProduct?>(product);
            }

            if (product.Status == CanonicalProductStatus.Merged && product.MergedIntoId.HasValue)
            {
                currentId = product.MergedIntoId.Value;
                continue;
            }

            return Task.FromResult<CanonicalProduct?>(null);
        }

        return Task.FromResult<CanonicalProduct?>(null);
    }

    public Task<CanonicalProduct?> GetByEanOrUpcAsync(string eanOrUpc, CancellationToken cancellationToken)
        => Task.FromResult(Products.FirstOrDefault(p => p.Status == CanonicalProductStatus.Active && p.EanOrUpc == eanOrUpc));

    public Task<CanonicalProduct?> GetByBrandAndModelOrMpnAsync(
        string brand,
        string? model,
        string? mpn,
        CancellationToken cancellationToken)
    {
        var lowerBrand = brand.ToLower();
        var lowerModel = model?.ToLower();
        var lowerMpn = mpn?.ToLower();

        var match = Products.FirstOrDefault(p =>
            p.Status == CanonicalProductStatus.Active &&
            p.Brand != null && p.Brand.ToLower() == lowerBrand &&
            ((lowerModel != null && p.Model != null && p.Model.ToLower() == lowerModel) ||
             (lowerMpn != null && p.Mpn != null && p.Mpn.ToLower() == lowerMpn)));

        return Task.FromResult(match);
    }

    public Task<CanonicalProduct?> FindActiveByIdentifierAsync(
        ProductIdentifierType type,
        string normalizedValue,
        string? normalizedBrand,
        IReadOnlySet<Guid> excludedProductIds,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(normalizedValue))
        {
            return Task.FromResult<CanonicalProduct?>(null);
        }

        if (type != ProductIdentifierType.Gtin && string.IsNullOrWhiteSpace(normalizedBrand))
        {
            return Task.FromResult<CanonicalProduct?>(null);
        }

        var normBrand = normalizedBrand?.Trim().ToLowerInvariant();
        var match = Identifiers
            .Where(i => i.IdentifierType == type && i.NormalizedValue == normalizedValue)
            .Where(i => type == ProductIdentifierType.Gtin || i.NormalizedBrand == normBrand)
            .Select(i => Products.FirstOrDefault(p => p.Id == i.CanonicalProductId))
            .FirstOrDefault(p => p is not null && p.Status == CanonicalProductStatus.Active && !excludedProductIds.Contains(p.Id));

        return Task.FromResult(match);
    }

    public Task<IReadOnlySet<Guid>> GetExcludedCanonicalProductIdsAsync(Guid storeListingId, CancellationToken cancellationToken)
    {
        IReadOnlySet<Guid> result = Exclusions
            .Where(e => e.StoreListingId == storeListingId)
            .Select(e => e.CanonicalProductId)
            .ToHashSet();

        return Task.FromResult(result);
    }

    public Task AddIdentifiersIfMissingAsync(
        Guid canonicalProductId,
        IReadOnlyList<(ProductIdentifierType Type, string Value, string? Brand)> identifiers,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        foreach (var item in identifiers)
        {
            var created = CanonicalProductIdentifier.Create(canonicalProductId, item.Type, item.Value, item.Brand, now);
            if (created.IsFailure)
            {
                continue;
            }

            var entity = created.Value;
            var existsForProduct = Identifiers.Any(i =>
                i.CanonicalProductId == canonicalProductId &&
                i.IdentifierType == entity.IdentifierType &&
                i.NormalizedValue == entity.NormalizedValue);

            if (existsForProduct)
            {
                continue;
            }

            if (entity.IdentifierType == ProductIdentifierType.Gtin &&
                Identifiers.Any(i => i.IdentifierType == ProductIdentifierType.Gtin && i.NormalizedValue == entity.NormalizedValue))
            {
                continue;
            }

            Identifiers.Add(entity);
        }

        return Task.CompletedTask;
    }

    public Task<CanonicalProduct?> GetByMasterSkuAsync(string masterSku, CancellationToken cancellationToken)
        => Task.FromResult(Products.FirstOrDefault(p => p.MasterSku == masterSku));

    public Task AddAsync(CanonicalProduct product, CancellationToken cancellationToken)
    {
        Products.Add(product);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<StoreListing>> GetListingsForCanonicalProductAsync(
        Guid canonicalProductId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<StoreListing> matched = Listings
            .Where(l => l.CanonicalProductId == canonicalProductId)
            .ToList();

        return Task.FromResult(matched);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }
}
