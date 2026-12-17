using FluentValidation;

namespace Mercora.Application.Catalog.IngestStoreListing;

public sealed class IngestStoreListingValidator : AbstractValidator<IngestStoreListingCommand>
{
    public IngestStoreListingValidator()
    {
        RuleFor(x => x.StoreId)
            .NotEmpty()
            .WithMessage("Store ID is required.");

        RuleFor(x => x.StoreSku)
            .NotEmpty()
            .WithMessage("Store SKU is required.");

        RuleFor(x => x.Url)
            .NotEmpty()
            .WithMessage("Listing URL is required.");

        RuleFor(x => x.RawTitle)
            .NotEmpty()
            .WithMessage("Raw title is required.");

        RuleFor(x => x.CurrentPrice)
            .GreaterThanOrEqualTo(0)
            .When(x => x.CurrentPrice.HasValue)
            .WithMessage("Current price cannot be negative.");

        RuleFor(x => x.Currency)
            .NotEmpty()
            .MaximumLength(3)
            .WithMessage("Currency code must be a 3-character code.");
    }
}
