namespace Mercora.Application.Abstractions;

public sealed record QuotaDeductionResult(
    bool IsSuccess,
    int RemainingCredits,
    string? ErrorMessage = null)
{
    public static QuotaDeductionResult Success(int remainingCredits)
        => new(true, remainingCredits);

    public static QuotaDeductionResult Failure(string errorMessage)
        => new(false, 0, errorMessage);
}

public sealed record QuotaTopUpResult(
    bool IsSuccess,
    int NewBalance,
    string? ErrorMessage = null)
{
    public static QuotaTopUpResult Success(int newBalance)
        => new(true, newBalance);

    public static QuotaTopUpResult Failure(string errorMessage)
        => new(false, 0, errorMessage);
}

public interface IQuotaService
{
    Task<QuotaDeductionResult> DeductCreditsAsync(
        Guid organizationId,
        int amount = 1,
        string? idempotencyKey = null,
        string? metadataJson = null,
        CancellationToken cancellationToken = default);

    Task<QuotaTopUpResult> AddCreditsAsync(
        Guid organizationId,
        int amount,
        Mercora.Domain.Enums.CreditTransactionType transactionType,
        string? idempotencyKey = null,
        string? metadataJson = null,
        CancellationToken cancellationToken = default);
}
