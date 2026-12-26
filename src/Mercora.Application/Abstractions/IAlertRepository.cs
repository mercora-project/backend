using Mercora.Application.Alerts;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;

namespace Mercora.Application.Abstractions;

public interface IAlertRepository
{
    Task<AlertRule?> GetRuleByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<AlertDelivery?> GetDeliveryByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<AlertRule>> GetRulesByOrganizationAsync(Guid organizationId, CancellationToken cancellationToken);
    Task<IReadOnlyList<AlertRule>> GetActiveRulesAsync(CancellationToken cancellationToken);
    Task AddRuleAsync(AlertRule rule, CancellationToken cancellationToken);
    void RemoveRule(AlertRule rule);
    Task<(IReadOnlyList<AlertDelivery> Items, long TotalCount)> GetDeliveriesByOrganizationAsync(
        Guid organizationId,
        Guid? ruleId,
        AlertDeliveryStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<DueAlertDeliveryItem>> GetDueDeliveriesAsync(
        DateTimeOffset nowUtc,
        int maxCount,
        CancellationToken cancellationToken);
    Task<long> GetCheckpointAsync(string key, CancellationToken cancellationToken);
    Task AdvanceCheckpointAsync(string key, long lastProcessedId, DateTimeOffset nowUtc, CancellationToken cancellationToken);
    Task<IReadOnlyList<ChangePeriodContext>> GetChangePeriodsAfterAsync(
        long lastPeriodId,
        int maxCount,
        CancellationToken cancellationToken);
    Task<int> AddDeliveriesIfMissingAsync(
        IReadOnlyList<AlertDelivery> deliveries,
        CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
