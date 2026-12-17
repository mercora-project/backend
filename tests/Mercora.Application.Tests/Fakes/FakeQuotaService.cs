using Mercora.Application.Abstractions;
using Mercora.Domain.Enums;

namespace Mercora.Application.Tests.Fakes;

public sealed class FakeQuotaService : IQuotaService
{
    public int AvailableCredits { get; set; } = 1000;
    public string? LastIdempotencyKey { get; private set; }
    public Guid? LastOrganizationId { get; private set; }
    public int LastAddedAmount { get; private set; }

    public Task<QuotaDeductionResult> DeductCreditsAsync(
        Guid organizationId,
        int amount = 1,
        string? idempotencyKey = null,
        string? metadataJson = null,
        CancellationToken cancellationToken = default)
    {
        LastOrganizationId = organizationId;
        LastIdempotencyKey = idempotencyKey;

        if (AvailableCredits < amount)
        {
            return Task.FromResult(QuotaDeductionResult.Failure("Insufficient credits."));
        }

        AvailableCredits -= amount;
        return Task.FromResult(QuotaDeductionResult.Success(AvailableCredits));
    }

    public Task<QuotaTopUpResult> AddCreditsAsync(
        Guid organizationId,
        int amount,
        CreditTransactionType transactionType,
        string? idempotencyKey = null,
        string? metadataJson = null,
        CancellationToken cancellationToken = default)
    {
        LastOrganizationId = organizationId;
        LastIdempotencyKey = idempotencyKey;
        LastAddedAmount = amount;

        AvailableCredits += amount;
        return Task.FromResult(QuotaTopUpResult.Success(AvailableCredits));
    }
}
