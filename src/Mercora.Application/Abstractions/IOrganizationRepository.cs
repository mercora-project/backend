using Mercora.Domain.Entities;

namespace Mercora.Application.Abstractions;

public interface IOrganizationRepository
{
    Task<Organization?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task AddAsync(Organization organization, CancellationToken cancellationToken);
    Task<IReadOnlyList<ApiKey>> GetApiKeysByOrganizationAsync(Guid organizationId, CancellationToken cancellationToken);
    Task<ApiKey?> GetApiKeyByIdAsync(Guid apiKeyId, CancellationToken cancellationToken);
    Task AddApiKeyAsync(ApiKey apiKey, CancellationToken cancellationToken);
    Task<(IReadOnlyList<CreditLedgerEntry> Items, long TotalCount)> GetCreditLedgerAsync(Guid organizationId, int page, int pageSize, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
