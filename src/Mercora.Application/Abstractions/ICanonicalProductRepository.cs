using Mercora.Domain.Entities;

namespace Mercora.Application.Abstractions;

public interface ICanonicalProductRepository
{
    Task<CanonicalProduct?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<CanonicalProduct?> GetByEanOrUpcAsync(string eanOrUpc, CancellationToken cancellationToken);
    Task<CanonicalProduct?> GetByBrandAndModelOrMpnAsync(string brand, string? model, string? mpn, CancellationToken cancellationToken);
    Task<CanonicalProduct?> GetByMasterSkuAsync(string masterSku, CancellationToken cancellationToken);
    Task AddAsync(CanonicalProduct product, CancellationToken cancellationToken);
    Task<IReadOnlyList<StoreListing>> GetListingsForCanonicalProductAsync(Guid canonicalProductId, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
