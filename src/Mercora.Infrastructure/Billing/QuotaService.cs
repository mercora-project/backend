using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Mercora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Billing;

public sealed class QuotaService(
    AppDbContext dbContext,
    TimeProvider timeProvider) : IQuotaService
{
    public async Task<QuotaDeductionResult> DeductCreditsAsync(
        Guid organizationId,
        int amount = 1,
        string? idempotencyKey = null,
        string? metadataJson = null,
        CancellationToken cancellationToken = default)
    {
        if (organizationId == Guid.Empty)
        {
            return QuotaDeductionResult.Failure("Invalid organization identifier.");
        }

        if (amount <= 0)
        {
            return QuotaDeductionResult.Failure("Deduction amount must be greater than zero.");
        }

        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var normalizedKey = idempotencyKey.Trim();
            var existing = await dbContext.CreditLedger
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.IdempotencyKey == normalizedKey, cancellationToken);

            if (existing is not null)
            {
                return QuotaDeductionResult.Success(existing.BalanceAfter);
            }
        }

        var now = timeProvider.GetUtcNow();

        var sql = """
            UPDATE organizations
            SET credit_balance = credit_balance - {0}, updated_at = {1}
            WHERE id = {2} AND credit_balance >= {0}
            RETURNING credit_balance;
            """;

        var balanceResults = await dbContext.Database
            .SqlQueryRaw<int>(sql, amount, now, organizationId)
            .ToListAsync(cancellationToken);

        if (balanceResults.Count == 0)
        {
            return QuotaDeductionResult.Failure("Insufficient credit balance or organization not found.");
        }

        var remainingBalance = balanceResults[0];

        var ledgerResult = CreditLedgerEntry.Create(
            organizationId,
            amount: -amount,
            balanceAfter: remainingBalance,
            CreditTransactionType.ApiRequest,
            idempotencyKey,
            metadataJson,
            now);

        if (ledgerResult.IsSuccess)
        {
            dbContext.CreditLedger.Add(ledgerResult.Value);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return QuotaDeductionResult.Success(remainingBalance);
    }

    public async Task<QuotaTopUpResult> AddCreditsAsync(
        Guid organizationId,
        int amount,
        CreditTransactionType transactionType,
        string? idempotencyKey = null,
        string? metadataJson = null,
        CancellationToken cancellationToken = default)
    {
        if (organizationId == Guid.Empty)
        {
            return QuotaTopUpResult.Failure("Invalid organization identifier.");
        }

        if (amount <= 0)
        {
            return QuotaTopUpResult.Failure("Credit amount must be greater than zero.");
        }

        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var normalizedKey = idempotencyKey.Trim();
            var existing = await dbContext.CreditLedger
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.IdempotencyKey == normalizedKey, cancellationToken);

            if (existing is not null)
            {
                return QuotaTopUpResult.Success(existing.BalanceAfter);
            }
        }

        var now = timeProvider.GetUtcNow();

        var sql = """
            UPDATE organizations
            SET credit_balance = credit_balance + {0}, updated_at = {1}
            WHERE id = {2}
            RETURNING credit_balance;
            """;

        var balanceResults = await dbContext.Database
            .SqlQueryRaw<int>(sql, amount, now, organizationId)
            .ToListAsync(cancellationToken);

        if (balanceResults.Count == 0)
        {
            return QuotaTopUpResult.Failure("Organization not found.");
        }

        var newBalance = balanceResults[0];

        var ledgerResult = CreditLedgerEntry.Create(
            organizationId,
            amount: amount,
            balanceAfter: newBalance,
            transactionType,
            idempotencyKey,
            metadataJson,
            now);

        if (ledgerResult.IsSuccess)
        {
            dbContext.CreditLedger.Add(ledgerResult.Value);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return QuotaTopUpResult.Success(newBalance);
    }
}
