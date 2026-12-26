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

        var extracted = ListingAttributeExtractor.Extract(listing.RawAttributesJson);
        var eanOrUpc = FirstNonEmpty(command.EanOrUpc, extracted.EanOrUpc);
        var model = FirstNonEmpty(command.Model, extracted.Model);
        var mpn = FirstNonEmpty(command.Mpn, extracted.Mpn);
        var categoryPath = FirstNonEmpty(command.CategoryPath, extracted.CategoryPath);
        var brand = string.IsNullOrWhiteSpace(listing.RawBrand) ? null : listing.RawBrand.Trim();
        var normalizedBrand = brand?.ToLowerInvariant();

        var identifiers = BuildIdentifierList(eanOrUpc, mpn, model, brand);
        var excludedIds = await canonicalProducts.GetExcludedCanonicalProductIdsAsync(listing.Id, cancellationToken);
        var now = timeProvider.GetUtcNow();

        if (eanOrUpc is not null)
        {
            var normalizedGtin = CanonicalProductIdentifier.NormalizeValue(eanOrUpc);
            var barcodeMatch = await canonicalProducts.FindActiveByIdentifierAsync(
                ProductIdentifierType.Gtin,
                normalizedGtin,
                normalizedBrand: null,
                excludedIds,
                cancellationToken);

            if (barcodeMatch is null)
            {
                var legacyBarcodeMatch = await canonicalProducts.GetByEanOrUpcAsync(eanOrUpc, cancellationToken);
                if (legacyBarcodeMatch is not null && !excludedIds.Contains(legacyBarcodeMatch.Id))
                {
                    barcodeMatch = legacyBarcodeMatch;
                }
            }

            if (barcodeMatch is not null)
            {
                listing.MatchTo(barcodeMatch.Id, 1.000m, MatchAlgorithm.ExactBarcode, now);
                await canonicalProducts.AddIdentifiersIfMissingAsync(barcodeMatch.Id, identifiers, now, cancellationToken);
                await canonicalProducts.SaveChangesAsync(cancellationToken);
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

        if (brand is not null && (mpn is not null || model is not null))
        {
            CanonicalProduct? specMatch = null;

            if (mpn is not null)
            {
                var normalizedMpn = CanonicalProductIdentifier.NormalizeValue(mpn);
                specMatch = await canonicalProducts.FindActiveByIdentifierAsync(
                    ProductIdentifierType.Mpn,
                    normalizedMpn,
                    normalizedBrand,
                    excludedIds,
                    cancellationToken);
            }

            if (specMatch is null && model is not null)
            {
                var normalizedModel = CanonicalProductIdentifier.NormalizeValue(model);
                specMatch = await canonicalProducts.FindActiveByIdentifierAsync(
                    ProductIdentifierType.ModelNumber,
                    normalizedModel,
                    normalizedBrand,
                    excludedIds,
                    cancellationToken);
            }

            if (specMatch is null)
            {
                var legacySpecMatch = await canonicalProducts.GetByBrandAndModelOrMpnAsync(
                    brand,
                    model,
                    mpn,
                    cancellationToken);

                if (legacySpecMatch is not null && !excludedIds.Contains(legacySpecMatch.Id))
                {
                    specMatch = legacySpecMatch;
                }
            }

            if (specMatch is not null)
            {
                listing.MatchTo(specMatch.Id, 0.980m, MatchAlgorithm.SpecFingerprint, now);
                await canonicalProducts.AddIdentifiersIfMissingAsync(specMatch.Id, identifiers, now, cancellationToken);
                await canonicalProducts.SaveChangesAsync(cancellationToken);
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
            brand,
            listing.RawAttributesJson,
            maxCandidates: 5,
            cancellationToken);

        var topCandidate = candidates
            .Where(c => !excludedIds.Contains(c.CanonicalProductId))
            .OrderByDescending(c => c.MatchScore)
            .FirstOrDefault();

        if (topCandidate is not null && topCandidate.MatchScore >= 0.85m)
        {
            listing.MatchTo(topCandidate.CanonicalProductId, topCandidate.MatchScore, MatchAlgorithm.AiEmbedding, now);
            await canonicalProducts.AddIdentifiersIfMissingAsync(topCandidate.CanonicalProductId, identifiers, now, cancellationToken);
            await canonicalProducts.SaveChangesAsync(cancellationToken);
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

        var skuBrand = brand ?? "UNBR";
        var brandPrefix = skuBrand.Length >= 4 ? skuBrand[..4].ToUpperInvariant() : skuBrand.ToUpperInvariant();
        var masterSku = $"MERC-{brandPrefix}-{Guid.NewGuid():N}"[..28].ToUpperInvariant();

        var newCanonicalResult = CanonicalProduct.Create(
            masterSku,
            listing.RawTitle,
            brand,
            model,
            eanOrUpc,
            mpn,
            categoryPath,
            extracted.SanitizedCanonicalSpecsJson,
            now);

        if (newCanonicalResult.IsFailure)
        {
            return Result.Fail<ResolveListingMatchResponse>(newCanonicalResult.Error);
        }

        var newCanonical = newCanonicalResult.Value;
        await canonicalProducts.AddAsync(newCanonical, cancellationToken);
        await canonicalProducts.SaveChangesAsync(cancellationToken);

        await canonicalProducts.AddIdentifiersIfMissingAsync(newCanonical.Id, identifiers, now, cancellationToken);
        listing.MatchTo(newCanonical.Id, 1.000m, MatchAlgorithm.NewCanonical, now);
        await canonicalProducts.SaveChangesAsync(cancellationToken);
        await storeListings.SaveChangesAsync(cancellationToken);

        return Result.Ok(new ResolveListingMatchResponse(
            listing.Id,
            newCanonical.Id,
            listing.MatchStatus,
            listing.MatchConfidence,
            listing.MatchAlgorithm,
            CreatedNewCanonical: true));
    }

    private static string? FirstNonEmpty(string? primary, string? fallback)
    {
        if (!string.IsNullOrWhiteSpace(primary))
        {
            return primary.Trim();
        }

        return string.IsNullOrWhiteSpace(fallback) ? null : fallback.Trim();
    }

    private static List<(ProductIdentifierType Type, string Value, string? Brand)> BuildIdentifierList(
        string? eanOrUpc,
        string? mpn,
        string? model,
        string? brand)
    {
        var list = new List<(ProductIdentifierType, string, string?)>();

        if (!string.IsNullOrWhiteSpace(eanOrUpc))
        {
            list.Add((ProductIdentifierType.Gtin, eanOrUpc, brand));
        }

        if (!string.IsNullOrWhiteSpace(mpn))
        {
            list.Add((ProductIdentifierType.Mpn, mpn, brand));
        }

        if (!string.IsNullOrWhiteSpace(model))
        {
            list.Add((ProductIdentifierType.ModelNumber, model, brand));
        }

        return list;
    }
}
