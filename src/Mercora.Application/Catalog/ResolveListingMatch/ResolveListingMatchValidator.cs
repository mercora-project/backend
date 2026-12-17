using FluentValidation;

namespace Mercora.Application.Catalog.ResolveListingMatch;

public sealed class ResolveListingMatchValidator : AbstractValidator<ResolveListingMatchCommand>
{
    public ResolveListingMatchValidator()
    {
        RuleFor(x => x.StoreListingId)
            .NotEmpty()
            .WithMessage("Store listing ID is required.");
    }
}
