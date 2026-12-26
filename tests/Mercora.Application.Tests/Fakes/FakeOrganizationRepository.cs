using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;

namespace Mercora.Application.Tests.Fakes;

internal sealed class FakeOrganizationRepository : IOrganizationRepository
{
    public List<Organization> Organizations { get; } = [];
    public List<ApiKey> ApiKeys { get; } = [];
    public List<CreditLedgerEntry> LedgerEntries { get; } = [];
    public int SaveChangesCallCount { get; private set; }

    public Task<Organization?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => Task.FromResult(Organizations.FirstOrDefault(o => o.Id == id));

    public Task AddAsync(Organization organization, CancellationToken cancellationToken)
    {
        Organizations.Add(organization);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ApiKey>> GetApiKeysByOrganizationAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        IReadOnlyList<ApiKey> result = ApiKeys
            .Where(k => k.OrganizationId == organizationId)
            .OrderByDescending(k => k.CreatedAt)
            .ToList();

        return Task.FromResult(result);
    }

    public Task<ApiKey?> GetApiKeyByIdAsync(Guid apiKeyId, CancellationToken cancellationToken)
        => Task.FromResult(ApiKeys.FirstOrDefault(k => k.Id == apiKeyId));

    public Task AddApiKeyAsync(ApiKey apiKey, CancellationToken cancellationToken)
    {
        ApiKeys.Add(apiKey);
        return Task.CompletedTask;
    }

    public Task<(IReadOnlyList<CreditLedgerEntry> Items, long TotalCount)> GetCreditLedgerAsync(
        Guid organizationId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var all = LedgerEntries
            .Where(e => e.OrganizationId == organizationId)
            .OrderByDescending(e => e.CreatedAt)
            .ToList();

        IReadOnlyList<CreditLedgerEntry> pageItems = all
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return Task.FromResult((pageItems, (long)all.Count));
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }
}
