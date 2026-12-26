using Mercora.Application.Abstractions;
using Mercora.Application.Alerts;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Mercora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Alerts;

public sealed class AlertRepository(AppDbContext dbContext) : IAlertRepository
{
    public Task<AlertRule?> GetRuleByIdAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.AlertRules.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<AlertDelivery?> GetDeliveryByIdAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.AlertDeliveries.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<AlertRule>> GetRulesByOrganizationAsync(Guid organizationId, CancellationToken cancellationToken)
        => await dbContext.AlertRules
            .AsNoTracking()
            .Where(r => r.OrganizationId == organizationId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AlertRule>> GetActiveRulesAsync(CancellationToken cancellationToken)
        => await dbContext.AlertRules
            .AsNoTracking()
            .Where(r => r.IsActive)
            .ToListAsync(cancellationToken);

    public async Task AddRuleAsync(AlertRule rule, CancellationToken cancellationToken)
        => await dbContext.AlertRules.AddAsync(rule, cancellationToken);

    public void RemoveRule(AlertRule rule)
        => dbContext.AlertRules.Remove(rule);

    public async Task<(IReadOnlyList<AlertDelivery> Items, long TotalCount)> GetDeliveriesByOrganizationAsync(
        Guid organizationId,
        Guid? ruleId,
        AlertDeliveryStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var query = dbContext.AlertDeliveries
            .AsNoTracking()
            .Where(d => d.OrganizationId == organizationId);

        if (ruleId.HasValue && ruleId.Value != Guid.Empty)
        {
            query = query.Where(d => d.AlertRuleId == ruleId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(d => d.Status == status.Value);
        }

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(d => d.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public async Task<IReadOnlyList<DueAlertDeliveryItem>> GetDueDeliveriesAsync(
        DateTimeOffset nowUtc,
        int maxCount,
        CancellationToken cancellationToken)
    {
        var rows = await (from d in dbContext.AlertDeliveries
                          join r in dbContext.AlertRules.AsNoTracking() on d.AlertRuleId equals r.Id
                          where r.IsActive
                                && (d.Status == AlertDeliveryStatus.Pending || d.Status == AlertDeliveryStatus.Failed)
                                && d.NextAttemptAt <= nowUtc
                          orderby d.NextAttemptAt, d.CreatedAt
                          select new DueAlertDeliveryItem(d, r.WebhookUrl, r.WebhookSecret, r.RuleType))
            .Take(maxCount)
            .ToListAsync(cancellationToken);

        return rows;
    }

    public async Task<long> GetCheckpointAsync(string key, CancellationToken cancellationToken)
    {
        var checkpoint = await dbContext.WorkerCheckpoints
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Key == key, cancellationToken);

        return checkpoint?.LastProcessedId ?? 0L;
    }

    public async Task AdvanceCheckpointAsync(string key, long lastProcessedId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        var checkpoint = await dbContext.WorkerCheckpoints
            .FirstOrDefaultAsync(c => c.Key == key, cancellationToken);

        if (checkpoint is null)
        {
            await dbContext.WorkerCheckpoints.AddAsync(WorkerCheckpoint.Create(key, lastProcessedId, nowUtc), cancellationToken);
            return;
        }

        checkpoint.AdvanceTo(lastProcessedId, nowUtc);
    }

    public async Task<IReadOnlyList<ChangePeriodContext>> GetChangePeriodsAfterAsync(
        long lastPeriodId,
        int maxCount,
        CancellationToken cancellationToken)
    {
        var rows = await (from p in dbContext.ListingPricePeriods.AsNoTracking()
                          join l in dbContext.StoreListings.AsNoTracking() on p.StoreListingId equals l.Id
                          join s in dbContext.Stores.AsNoTracking() on l.StoreId equals s.Id
                          join c in dbContext.CanonicalProducts.AsNoTracking() on l.CanonicalProductId equals c.Id into cg
                          from cp in cg.DefaultIfEmpty()
                          where p.Id > lastPeriodId
                                && (p.PriceChanged || p.StockChanged || p.SellerChanged)
                          orderby p.Id
                          select new ChangePeriodContext(
                              p.Id,
                              l.Id,
                              l.CanonicalProductId,
                              cp != null ? cp.MasterSku : null,
                              cp != null ? cp.Title : l.RawTitle,
                              cp != null ? cp.Brand : l.RawBrand,
                              s.Id,
                              s.Name,
                              s.CountryCode,
                              l.StoreSku,
                              l.Url,
                              p.Currency,
                              p.Price,
                              p.PreviousPrice,
                              p.PriceChangePercent,
                              p.InStock,
                              p.SellerName,
                              p.PreviousSellerName,
                              p.IsFirstParty,
                              p.PriceChanged,
                              p.StockChanged,
                              p.SellerChanged,
                              p.StartedAt))
            .Take(maxCount)
            .ToListAsync(cancellationToken);

        return rows;
    }

    public async Task<int> AddDeliveriesIfMissingAsync(
        IReadOnlyList<AlertDelivery> deliveries,
        CancellationToken cancellationToken)
    {
        if (deliveries.Count == 0)
        {
            return 0;
        }

        var ruleIds = deliveries.Select(d => d.AlertRuleId).Distinct().ToList();
        var periodIds = deliveries.Select(d => d.ListingPricePeriodId).Distinct().ToList();

        var existingKeys = (await dbContext.AlertDeliveries
            .AsNoTracking()
            .Where(d => ruleIds.Contains(d.AlertRuleId) && periodIds.Contains(d.ListingPricePeriodId))
            .Select(d => new { d.AlertRuleId, d.ListingPricePeriodId })
            .ToListAsync(cancellationToken))
            .Select(x => (x.AlertRuleId, x.ListingPricePeriodId))
            .ToHashSet();

        var seen = new HashSet<(Guid, long)>();
        var toAdd = new List<AlertDelivery>();

        foreach (var delivery in deliveries)
        {
            var key = (delivery.AlertRuleId, delivery.ListingPricePeriodId);
            if (existingKeys.Contains(key) || !seen.Add(key))
            {
                continue;
            }

            toAdd.Add(delivery);
        }

        if (toAdd.Count > 0)
        {
            await dbContext.AlertDeliveries.AddRangeAsync(toAdd, cancellationToken);
        }

        return toAdd.Count;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}
