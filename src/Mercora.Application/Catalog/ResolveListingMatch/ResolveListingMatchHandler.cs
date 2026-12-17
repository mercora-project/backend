using FluentValidation;
using Mercora.Application.Abstractions;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;

namespace Mercora.Application.Catalog.ResolveListingMatch;

public sealed class ResolveListingMatchHandler(
    IValidator<ResolveListingMatchCommand> validator,
    IStoreListingRepository storeListings,
    ICanonicalProductRepository canonicalProducts,
    IProductSearchService productSearch,
    TimeProvider timeProvider)
{
    public async Task<Result<ResolveListingMatchResponse>> HandleAsync(
        ResolveListingMatchCommand command,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            var errors = string.Join(" ", validation.Errors.Select(e => e.ErrorMessage));
            return Result.Fail<ResolveListingMatchResponse>(Error.Invalid(errors));
        }

        var listing = await storeListings.GetByIdAsync(command.StoreListingId, cancellationToken);
        if (listing is null)
        {
            return Result.Fail<ResolveListingMatchResponse>(Error.NotFound("Store listing not found."));
        }

        var now = timeProvider.GetUtcNow();

        if (!string.IsNullOrWhiteSpace(command.EanOrUpc))
        {
            var barcodeMatch = await canonicalProducts.GetByEanOrUpcAsync(
                command.EanOrUpc.Trim(),
                cancellationToken);

            if (barcodeMatch is not null)
            {
                listing.MatchTo(barcodeMatch.Id, 1.000m, MatchAlgorithm.ExactBarcode, now);
                await storeListings.SaveChangesAsync(cancellationToken);

                return Result.Ok(new ResolveListingMatchResponse(
                    listing.Id,
                    barcodeMatch.Id,
                    listing.MatchStatus,
                    listing.MatchConfidence,
                    listing.MatchAlgorithm,
                    CreatedNewCanonical: false));
            }
        }

        if (!string.IsNullOrWhiteSpace(listing.RawBrand) &&
            (!string.IsNullOrWhiteSpace(command.Model) || !string.IsNullOrWhiteSpace(command.Mpn)))
        {
            var specMatch = await canonicalProducts.GetByBrandAndModelOrMpnAsync(
                listing.RawBrand.Trim(),
                command.Model?.Trim(),
                command.Mpn?.Trim(),
                cancellationToken);

            if (specMatch is not null)
            {
                listing.MatchTo(specMatch.Id, 0.980m, MatchAlgorithm.SpecFingerprint, now);
                await storeListings.SaveChangesAsync(cancellationToken);

                return Result.Ok(new ResolveListingMatchResponse(
                    listing.Id,
                    specMatch.Id,
                    listing.MatchStatus,
                    listing.MatchConfidence,
                    listing.MatchAlgorithm,
                    CreatedNewCanonical: false));
            }
        }

        var candidates = await productSearch.SearchCandidatesAsync(
            listing.RawTitle,
            listing.RawBrand,
            listing.RawAttributesJson,
            maxCandidates: 5,
            cancellationToken);

        var topCandidate = candidates.OrderByDescending(c => c.MatchScore).FirstOrDefault();

        if (topCandidate is not null && topCandidate.MatchScore >= 0.85m)
        {
            listing.MatchTo(topCandidate.CanonicalProductId, topCandidate.MatchScore, MatchAlgorithm.AiEmbedding, now);
            await storeListings.SaveChangesAsync(cancellationToken);

            return Result.Ok(new ResolveListingMatchResponse(
                listing.Id,
                topCandidate.CanonicalProductId,
                listing.MatchStatus,
                listing.MatchConfidence,
                listing.MatchAlgorithm,
                CreatedNewCanonical: false));
        }

        if (topCandidate is not null && topCandidate.MatchScore >= 0.70m)
        {
            listing.FlagForReview(topCandidate.MatchScore, MatchAlgorithm.AiEmbedding, now);
            await storeListings.SaveChangesAsync(cancellationToken);

            return Result.Ok(new ResolveListingMatchResponse(
                listing.Id,
                topCandidate.CanonicalProductId,
                listing.MatchStatus,
                listing.MatchConfidence,
                listing.MatchAlgorithm,
                CreatedNewCanonical: false));
        }

        var brand = string.IsNullOrWhiteSpace(listing.RawBrand) ? "GENERIC" : listing.RawBrand.Trim();
        var brandPrefix = brand.Length >= 4 ? brand[..4].ToUpperInvariant() : brand.ToUpperInvariant();
        var masterSku = $"MERC-{brandPrefix}-{Guid.NewGuid():N}"[..28].ToUpperInvariant();

        var newCanonicalResult = CanonicalProduct.Create(
            masterSku,
            listing.RawTitle,
            brand,
            command.Model,
            command.EanOrUpc,
            command.Mpn,
            command.CategoryPath,
            listing.RawAttributesJson,
            now);

        if (newCanonicalResult.IsFailure)
        {
            return Result.Fail<ResolveListingMatchResponse>(newCanonicalResult.Error);
        }

        var newCanonical = newCanonicalResult.Value;
        await canonicalProducts.AddAsync(newCanonical, cancellationToken);
        await canonicalProducts.SaveChangesAsync(cancellationToken);

        listing.MatchTo(newCanonical.Id, 1.000m, MatchAlgorithm.Manual, now);
        await storeListings.SaveChangesAsync(cancellationToken);

        return Result.Ok(new ResolveListingMatchResponse(
            listing.Id,
            newCanonical.Id,
            listing.MatchStatus,
            listing.MatchConfidence,
            listing.MatchAlgorithm,
            CreatedNewCanonical: true));
    }
}
