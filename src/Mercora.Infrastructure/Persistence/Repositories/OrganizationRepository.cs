using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Persistence.Repositories;

public sealed class OrganizationRepository(AppDbContext dbContext) : IOrganizationRepository
{
    public Task<Organization?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task AddAsync(Organization organization, CancellationToken cancellationToken)
        => await dbContext.Organizations.AddAsync(organization, cancellationToken);

    public async Task<IReadOnlyList<ApiKey>> GetApiKeysByOrganizationAsync(Guid organizationId, CancellationToken cancellationToken)
        => await dbContext.ApiKeys
            .AsNoTracking()
            .Where(k => k.OrganizationId == organizationId)
            .OrderByDescending(k => k.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<ApiKey?> GetApiKeyByIdAsync(Guid apiKeyId, CancellationToken cancellationToken)
        => dbContext.ApiKeys.FirstOrDefaultAsync(k => k.Id == apiKeyId, cancellationToken);

    public async Task AddApiKeyAsync(ApiKey apiKey, CancellationToken cancellationToken)
        => await dbContext.ApiKeys.AddAsync(apiKey, cancellationToken);

    public async Task<(IReadOnlyList<CreditLedgerEntry> Items, long TotalCount)> GetCreditLedgerAsync(
        Guid organizationId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var query = dbContext.CreditLedger
            .AsNoTracking()
            .Where(e => e.OrganizationId == organizationId);

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(e => e.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}
