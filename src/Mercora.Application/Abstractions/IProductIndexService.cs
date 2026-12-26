using Mercora.Domain.Entities;

namespace Mercora.Application.Abstractions;

public interface IProductIndexService
{
    Task EnsureIndexCreatedAsync(CancellationToken cancellationToken = default);

    Task IndexProductAsync(CanonicalProduct product, CancellationToken cancellationToken = default);

    Task IndexProductsAsync(IEnumerable<CanonicalProduct> products, CancellationToken cancellationToken = default);

    Task SyncProductsByIdsAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken = default);

    Task DeleteProductAsync(Guid productId, CancellationToken cancellationToken = default);
}
