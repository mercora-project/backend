using FluentValidation;
using Mercora.Application.Abstractions;
using Mercora.Domain.Common;
using Mercora.Domain.Enums;

namespace Mercora.Application.Billing;

public sealed class ClaimCreditPackageHandler(
    IValidator<ClaimCreditPackageCommand> validator,
    IQuotaService quotaService)
{
    public async Task<Result<ClaimCreditPackageResponse>> HandleAsync(
        ClaimCreditPackageCommand command,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            var errors = string.Join(" ", validation.Errors.Select(e => e.ErrorMessage));
            return Result.Fail<ClaimCreditPackageResponse>(Error.Invalid(errors));
        }

        var package = BillingPlans.FindById(command.PackageId);
        if (package is null)
        {
            return Result.Fail<ClaimCreditPackageResponse>(Error.NotFound("Credit package not found."));
        }

        var metadata = $"{{\"package_id\":\"{package.Id}\",\"price_aed\":{package.PriceAed},\"is_free_promo\":true}}";

        var topUpResult = await quotaService.AddCreditsAsync(
            command.OrganizationId,
            package.Credits,
            CreditTransactionType.PackagePurchase,
            command.IdempotencyKey,
            metadata,
            cancellationToken);

        if (!topUpResult.IsSuccess)
        {
            return Result.Fail<ClaimCreditPackageResponse>(Error.Invalid(topUpResult.ErrorMessage ?? "Failed to add credits."));
        }

        return Result.Ok(new ClaimCreditPackageResponse(
            command.OrganizationId,
            package.Id,
            package.Name,
            package.Credits,
            package.PriceAed,
            topUpResult.NewBalance));
    }
}
