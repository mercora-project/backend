using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Persistence.Repositories;

public sealed class StoreRepository(AppDbContext dbContext) : IStoreRepository
{
    public async Task<IReadOnlyList<Store>> GetAllAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Stores.AsNoTracking().Where(s => s.IsActive).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Store>> GetAllIncludingInactiveAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Stores.AsNoTracking().OrderBy(s => s.Name).ThenBy(s => s.CountryCode).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Store>> GetActiveTrackedAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Stores.Where(s => s.IsActive).OrderBy(s => s.Name).ThenBy(s => s.CountryCode).ToListAsync(cancellationToken);
    }

    public async Task<Store?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return await dbContext.Stores.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public async Task<Store?> GetByIdTrackedAsync(Guid id, CancellationToken cancellationToken)
    {
        return await dbContext.Stores.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}
