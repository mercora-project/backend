using FluentValidation;

namespace Mercora.Application.Billing;

public sealed class ClaimCreditPackageValidator : AbstractValidator<ClaimCreditPackageCommand>
{
    public ClaimCreditPackageValidator()
    {
        RuleFor(x => x.OrganizationId)
            .NotEmpty()
            .WithMessage("Organization ID is required.");

        RuleFor(x => x.PackageId)
            .NotEmpty()
            .WithMessage("Package ID is required.");
    }
}
