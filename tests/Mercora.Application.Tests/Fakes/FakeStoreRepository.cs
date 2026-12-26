using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;

namespace Mercora.Application.Tests.Fakes;

public sealed class FakeStoreRepository : IStoreRepository
{
    public List<Store> Stores { get; } = [];
    public int SaveChangesCallCount { get; private set; }

    public Task<IReadOnlyList<Store>> GetAllAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Store>>(Stores.Where(s => s.IsActive).ToList());

    public Task<IReadOnlyList<Store>> GetAllIncludingInactiveAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Store>>(Stores.ToList());

    public Task<IReadOnlyList<Store>> GetActiveTrackedAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Store>>(Stores.Where(s => s.IsActive).ToList());

    public Task<Store?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => Task.FromResult(Stores.FirstOrDefault(s => s.Id == id));

    public Task<Store?> GetByIdTrackedAsync(Guid id, CancellationToken cancellationToken)
        => Task.FromResult(Stores.FirstOrDefault(s => s.Id == id));

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }
}
