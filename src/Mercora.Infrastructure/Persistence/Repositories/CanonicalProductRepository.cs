using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Persistence.Repositories;

public sealed class CanonicalProductRepository(AppDbContext dbContext) : ICanonicalProductRepository
{
    public Task<CanonicalProduct?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.CanonicalProducts.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<CanonicalProduct?> GetByEanOrUpcAsync(string eanOrUpc, CancellationToken cancellationToken)
        => dbContext.CanonicalProducts.FirstOrDefaultAsync(p => p.EanOrUpc == eanOrUpc, cancellationToken);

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
            p => p.Brand.ToLower() == lowerBrand &&
                 ((lowerModel != null && p.Model != null && p.Model.ToLower() == lowerModel) ||
                  (lowerMpn != null && p.Mpn != null && p.Mpn.ToLower() == lowerMpn)),
            cancellationToken);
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
