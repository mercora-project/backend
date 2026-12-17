using Mercora.Domain.Common;
using Mercora.Domain.Enums;

namespace Mercora.Domain.Entities;

public sealed class CreditLedgerEntry : Entity<Guid>
{
    private CreditLedgerEntry()
    {
    }

    private CreditLedgerEntry(
        Guid id,
        Guid organizationId,
        int amount,
        int balanceAfter,
        CreditTransactionType transactionType,
        string? idempotencyKey,
        string? metadataJson,
        DateTimeOffset now)
    {
        Id = id;
        OrganizationId = organizationId;
        Amount = amount;
        BalanceAfter = balanceAfter;
        TransactionType = transactionType;
        IdempotencyKey = idempotencyKey;
        MetadataJson = metadataJson;
        CreatedAt = now;
    }

    public Guid OrganizationId { get; private set; }

    public int Amount { get; private set; }

    public int BalanceAfter { get; private set; }

    public CreditTransactionType TransactionType { get; private set; }

    public string? IdempotencyKey { get; private set; }

    public string? MetadataJson { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Result<CreditLedgerEntry> Create(
        Guid organizationId,
        int amount,
        int balanceAfter,
        CreditTransactionType transactionType,
        string? idempotencyKey,
        string? metadataJson,
        DateTimeOffset now)
    {
        if (organizationId == Guid.Empty)
        {
            return Result.Fail<CreditLedgerEntry>(Error.Invalid("Organization ID is required."));
        }

        if (amount == 0)
        {
            return Result.Fail<CreditLedgerEntry>(Error.Invalid("Transaction amount cannot be zero."));
        }

        if (balanceAfter < 0)
        {
            return Result.Fail<CreditLedgerEntry>(Error.Invalid("Balance after transaction cannot be negative."));
        }

        return Result.Ok(new CreditLedgerEntry(
            Guid.NewGuid(),
            organizationId,
            amount,
            balanceAfter,
            transactionType,
            string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim(),
            string.IsNullOrWhiteSpace(metadataJson) ? null : metadataJson.Trim(),
            RequireUtc(now)));
    }

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
