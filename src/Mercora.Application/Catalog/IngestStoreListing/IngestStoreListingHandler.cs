using System.Text.Json;
using FluentValidation;
using Mercora.Application.Abstractions;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;

namespace Mercora.Application.Catalog.IngestStoreListing;

public sealed class IngestStoreListingHandler(
    IValidator<IngestStoreListingCommand> validator,
    IStoreListingRepository storeListings)
{
    public async Task<Result<IngestStoreListingResponse>> HandleAsync(
        IngestStoreListingCommand command,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            var errors = string.Join(" ", validation.Errors.Select(e => e.ErrorMessage));
            return Result.Fail<IngestStoreListingResponse>(Error.Invalid(errors));
        }

        if (command.CrawledAt.Offset != TimeSpan.Zero)
        {
            return Result.Fail<IngestStoreListingResponse>(Error.Invalid("Crawl timestamp must be UTC."));
        }

        var isFirstParty = ExtractIsFirstParty(command.RawAttributesJson);

        var existingListing = await storeListings.GetByStoreAndSkuAsync(
            command.StoreId,
            command.StoreSku,
            cancellationToken);

        if (existingListing is null)
        {
            var creation = StoreListing.Create(
                command.StoreId,
                command.StoreSku,
                command.Url,
                command.RawTitle,
                command.RawBrand,
                command.CurrentPrice,
                command.OriginalPrice,
                command.InStock,
                command.SellerName,
                command.IsPrimeOrExpress,
                command.RawAttributesJson,
                command.CrawledAt,
                command.Currency,
                command.CurrentPriceUsd,
                command.OriginalPriceUsd,
                command.FxRateUsed);

            if (creation.IsFailure)
            {
                return Result.Fail<IngestStoreListingResponse>(creation.Error);
            }

            var newListing = creation.Value;
            await storeListings.AddListingAsync(newListing, cancellationToken);

            var periodResult = ListingPricePeriod.StartNew(
                newListing.Id,
                newListing.CurrentPrice,
                newListing.OriginalPrice,
                newListing.InStock,
                newListing.SellerName,
                previousPrice: null,
                command.CrawledAt,
                newListing.Currency,
                newListing.CurrentPriceUsd,
                newListing.OriginalPriceUsd,
                command.FxRateUsed,
                priceChanged: newListing.CurrentPrice.HasValue,
                stockChanged: false,
                sellerChanged: false,
                isPrimeOrExpress: newListing.IsPrimeOrExpress,
                isFirstParty: isFirstParty,
                previousSellerName: null);

            if (periodResult.IsSuccess)
            {
                await storeListings.AddPricePeriodAsync(periodResult.Value, cancellationToken);
            }

            await storeListings.SaveChangesAsync(cancellationToken);

            return Result.Ok(new IngestStoreListingResponse(
                newListing.Id,
                IsNewListing: true,
                PriceChanged: newListing.CurrentPrice.HasValue,
                newListing.CurrentPrice,
                command.CrawledAt,
                newListing.Currency,
                newListing.CurrentPriceUsd));
        }

        var oldPrice = existingListing.CurrentPrice;
        var oldPriceUsd = existingListing.CurrentPriceUsd;
        var oldInStock = existingListing.InStock;
        var oldSellerName = existingListing.SellerName;
        var oldCurrency = existingListing.Currency;

        var priceChanged = existingListing.UpdateCrawlPrice(
            command.CurrentPrice,
            command.OriginalPrice,
            command.InStock,
            command.SellerName,
            command.IsPrimeOrExpress,
            command.CrawledAt,
            command.Currency,
            command.CurrentPriceUsd,
            command.OriginalPriceUsd,
            command.FxRateUsed);

        if (!string.Equals(oldCurrency, existingListing.Currency, StringComparison.Ordinal))
        {
            priceChanged = true;
        }

        var stockChanged = oldInStock != existingListing.InStock;
        var sellerChanged = !string.Equals(oldSellerName, existingListing.SellerName, StringComparison.Ordinal);

        if (!string.IsNullOrWhiteSpace(command.RawAttributesJson))
        {
            existingListing.UpdateAttributes(command.RawAttributesJson, command.CrawledAt);
        }

        var activePeriod = await storeListings.GetCurrentPricePeriodAsync(
            existingListing.Id,
            cancellationToken);

        if (priceChanged || stockChanged || sellerChanged)
        {
            if (activePeriod is not null)
            {
                activePeriod.Close(command.CrawledAt);
            }

            var newPeriod = ListingPricePeriod.StartNew(
                existingListing.Id,
                existingListing.CurrentPrice,
                existingListing.OriginalPrice,
                existingListing.InStock,
                existingListing.SellerName,
                previousPrice: priceChanged ? oldPrice : null,
                command.CrawledAt,
                existingListing.Currency,
                existingListing.CurrentPriceUsd,
                existingListing.OriginalPriceUsd,
                command.FxRateUsed,
                previousPriceUsd: priceChanged ? oldPriceUsd : null,
                priceChanged: priceChanged,
                stockChanged: stockChanged,
                sellerChanged: sellerChanged,
                isPrimeOrExpress: command.IsPrimeOrExpress,
                isFirstParty: isFirstParty,
                previousSellerName: sellerChanged ? oldSellerName : null);

            if (newPeriod.IsSuccess)
            {
                await storeListings.AddPricePeriodAsync(newPeriod.Value, cancellationToken);
            }
        }
        else
        {
            if (activePeriod is not null)
            {
                activePeriod.ConfirmPrice(command.CrawledAt);
            }
            else
            {
                var newPeriod = ListingPricePeriod.StartNew(
                    existingListing.Id,
                    existingListing.CurrentPrice,
                    existingListing.OriginalPrice,
                    existingListing.InStock,
                    existingListing.SellerName,
                    previousPrice: null,
                    command.CrawledAt,
                    existingListing.Currency,
                    existingListing.CurrentPriceUsd,
                    existingListing.OriginalPriceUsd,
                    command.FxRateUsed,
                    priceChanged: existingListing.CurrentPrice.HasValue,
                    stockChanged: false,
                    sellerChanged: false,
                    isPrimeOrExpress: command.IsPrimeOrExpress,
                    isFirstParty: isFirstParty,
                    previousSellerName: null);

                if (newPeriod.IsSuccess)
                {
                    await storeListings.AddPricePeriodAsync(newPeriod.Value, cancellationToken);
                }
            }
        }

        await storeListings.SaveChangesAsync(cancellationToken);

        return Result.Ok(new IngestStoreListingResponse(
            existingListing.Id,
            IsNewListing: false,
            PriceChanged: priceChanged,
            existingListing.CurrentPrice,
            command.CrawledAt,
            existingListing.Currency,
            existingListing.CurrentPriceUsd));
    }

    private static bool? ExtractIsFirstParty(string? rawAttributesJson)
    {
        if (string.IsNullOrWhiteSpace(rawAttributesJson))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(rawAttributesJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("is_first_party", out var prop) &&
                prop.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return prop.GetBoolean();
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }
}
