using Mercora.Domain.Entities;
using Mercora.Domain.Enums;

namespace Mercora.Application.Abstractions;

public interface ICanonicalProductRepository
{
    Task<CanonicalProduct?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<CanonicalProduct?> GetActiveByIdResolvingMergeAsync(Guid id, CancellationToken cancellationToken);
    Task<CanonicalProduct?> GetByEanOrUpcAsync(string eanOrUpc, CancellationToken cancellationToken);
    Task<CanonicalProduct?> GetByBrandAndModelOrMpnAsync(string brand, string? model, string? mpn, CancellationToken cancellationToken);
    Task<CanonicalProduct?> FindActiveByIdentifierAsync(ProductIdentifierType type, string normalizedValue, string? normalizedBrand, IReadOnlySet<Guid> excludedProductIds, CancellationToken cancellationToken);
    Task<IReadOnlySet<Guid>> GetExcludedCanonicalProductIdsAsync(Guid storeListingId, CancellationToken cancellationToken);
    Task AddIdentifiersIfMissingAsync(Guid canonicalProductId, IReadOnlyList<(ProductIdentifierType Type, string Value, string? Brand)> identifiers, DateTimeOffset now, CancellationToken cancellationToken);
    Task<CanonicalProduct?> GetByMasterSkuAsync(string masterSku, CancellationToken cancellationToken);
    Task AddAsync(CanonicalProduct product, CancellationToken cancellationToken);
    Task<IReadOnlyList<StoreListing>> GetListingsForCanonicalProductAsync(Guid canonicalProductId, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
