using Mercora.Domain.Entities;

namespace Mercora.Application.Abstractions;

public interface IStoreRepository
{
    Task<IReadOnlyList<Store>> GetAllAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<Store>> GetAllIncludingInactiveAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<Store>> GetActiveTrackedAsync(CancellationToken cancellationToken);
    Task<Store?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<Store?> GetByIdTrackedAsync(Guid id, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
