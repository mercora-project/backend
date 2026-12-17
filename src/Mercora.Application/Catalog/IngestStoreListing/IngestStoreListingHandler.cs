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

            if (command.CurrentPrice.HasValue)
            {
                var periodResult = ListingPricePeriod.StartNew(
                    newListing.Id,
                    command.CurrentPrice.Value,
                    command.OriginalPrice,
                    command.InStock,
                    command.SellerName,
                    previousPrice: null,
                    command.CrawledAt,
                    command.Currency,
                    command.CurrentPriceUsd,
                    command.OriginalPriceUsd,
                    command.FxRateUsed);

                if (periodResult.IsSuccess)
                {
                    await storeListings.AddPricePeriodAsync(periodResult.Value, cancellationToken);
                }
            }

            await storeListings.SaveChangesAsync(cancellationToken);

            return Result.Ok(new IngestStoreListingResponse(
                newListing.Id,
                IsNewListing: true,
                PriceChanged: true,
                newListing.CurrentPrice,
                command.CrawledAt,
                newListing.Currency,
                newListing.CurrentPriceUsd));
        }

        var currentPrice = command.CurrentPrice ?? existingListing.CurrentPrice ?? 0m;
        var priceChanged = existingListing.UpdateCrawlPrice(
            currentPrice,
            command.OriginalPrice,
            command.InStock,
            command.SellerName,
            command.IsPrimeOrExpress,
            command.CrawledAt,
            command.Currency,
            command.CurrentPriceUsd,
            command.OriginalPriceUsd,
            command.FxRateUsed);

        if (!string.IsNullOrWhiteSpace(command.RawAttributesJson))
        {
            existingListing.UpdateAttributes(command.RawAttributesJson, command.CrawledAt);
        }

        var activePeriod = await storeListings.GetCurrentPricePeriodAsync(
            existingListing.Id,
            cancellationToken);

        if (priceChanged)
        {
            decimal? previousPrice = activePeriod?.Price;
            decimal? previousPriceUsd = activePeriod?.PriceUsd;

            if (activePeriod is not null)
            {
                activePeriod.Close(command.CrawledAt);
            }

            if (command.CurrentPrice.HasValue)
            {
                var newPeriod = ListingPricePeriod.StartNew(
                    existingListing.Id,
                    command.CurrentPrice.Value,
                    command.OriginalPrice,
                    command.InStock,
                    command.SellerName,
                    previousPrice,
                    command.CrawledAt,
                    existingListing.Currency,
                    command.CurrentPriceUsd,
                    command.OriginalPriceUsd,
                    command.FxRateUsed,
                    previousPriceUsd);

                if (newPeriod.IsSuccess)
                {
                    await storeListings.AddPricePeriodAsync(newPeriod.Value, cancellationToken);
                }
            }
        }
        else
        {
            if (activePeriod is not null)
            {
                activePeriod.ConfirmPrice(command.CrawledAt);
            }
            else if (command.CurrentPrice.HasValue)
            {
                var newPeriod = ListingPricePeriod.StartNew(
                    existingListing.Id,
                    command.CurrentPrice.Value,
                    command.OriginalPrice,
                    command.InStock,
                    command.SellerName,
                    previousPrice: null,
                    command.CrawledAt,
                    existingListing.Currency,
                    command.CurrentPriceUsd,
                    command.OriginalPriceUsd,
                    command.FxRateUsed);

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
}
