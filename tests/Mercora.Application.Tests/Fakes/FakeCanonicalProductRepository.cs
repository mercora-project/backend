using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;

namespace Mercora.Application.Tests.Fakes;

public sealed class FakeCanonicalProductRepository : ICanonicalProductRepository
{
    public List<CanonicalProduct> Products { get; } = [];
    public List<StoreListing> Listings { get; } = [];
    public int SaveChangesCallCount { get; private set; }

    public Task<CanonicalProduct?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => Task.FromResult(Products.FirstOrDefault(p => p.Id == id));

    public Task<CanonicalProduct?> GetByEanOrUpcAsync(string eanOrUpc, CancellationToken cancellationToken)
        => Task.FromResult(Products.FirstOrDefault(p => p.EanOrUpc == eanOrUpc));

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
            p.Brand.ToLower() == lowerBrand &&
            ((lowerModel != null && p.Model != null && p.Model.ToLower() == lowerModel) ||
             (lowerMpn != null && p.Mpn != null && p.Mpn.ToLower() == lowerMpn)));

        return Task.FromResult(match);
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
