using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;

namespace Mercora.Application.Tests.Fakes;

public sealed class FakeStoreRepository : IStoreRepository
{
    public List<Store> Stores { get; } = [];

    public Task<IReadOnlyList<Store>> GetAllAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Store>>(Stores);

    public Task<Store?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => Task.FromResult(Stores.FirstOrDefault(s => s.Id == id));
}
