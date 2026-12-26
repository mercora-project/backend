using Mercora.Application.Abstractions;
using Mercora.Application.Market;
using Mercora.Domain.Common;
using Mercora.Domain.Enums;
using Mercora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Market;

public sealed class PostgresMarketFeedService(
    AppDbContext dbContext,
    TimeProvider timeProvider) : IMarketFeedService
{
    public async Task<PagedResult<MarketChangeEventDto>> GetMarketChangesAsync(
        MarketChangesQuery query,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var since = (query.Since ?? now.AddHours(-24)).ToUniversalTime();
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 100 ? 50 : query.PageSize;
        var targetCurrency = NormalizeCurrency(query.Currency);
        var countryCodes = ParseCountryCodes(query.Country);

        var dbQuery = from p in dbContext.ListingPricePeriods.AsNoTracking()
                      join l in dbContext.StoreListings.AsNoTracking() on p.StoreListingId equals l.Id
                      join s in dbContext.Stores.AsNoTracking() on l.StoreId equals s.Id
                      join c in dbContext.CanonicalProducts.AsNoTracking() on l.CanonicalProductId equals c.Id into cg
                      from cp in cg.DefaultIfEmpty()
                      where (p.PriceChanged || p.StockChanged || p.SellerChanged)
                            && p.StartedAt >= since
                      select new { Period = p, Listing = l, Store = s, Canonical = cp };

        if (countryCodes.Count > 0)
        {
            dbQuery = dbQuery.Where(x => countryCodes.Contains(x.Store.CountryCode));
        }

        if (query.StoreId.HasValue && query.StoreId.Value != Guid.Empty)
        {
            var storeId = query.StoreId.Value;
            dbQuery = dbQuery.Where(x => x.Store.Id == storeId);
        }

        if (query.CanonicalProductId.HasValue && query.CanonicalProductId.Value != Guid.Empty)
        {
            var canonicalId = query.CanonicalProductId.Value;
            dbQuery = dbQuery.Where(x => x.Listing.CanonicalProductId == canonicalId);
        }

        if (!string.IsNullOrWhiteSpace(query.Brand))
        {
            var brandLower = query.Brand.Trim().ToLower();
            dbQuery = dbQuery.Where(x =>
                ((x.Canonical != null && x.Canonical.Brand != null ? x.Canonical.Brand : x.Listing.RawBrand) ?? "").ToLower() == brandLower);
        }

        if (query.MinDropPercent.HasValue && query.MinDropPercent.Value > 0)
        {
            var threshold = -Math.Abs(query.MinDropPercent.Value);
            dbQuery = dbQuery.Where(x => x.Period.PriceChanged && x.Period.PriceChangePercent.HasValue && x.Period.PriceChangePercent.Value <= threshold);
        }

        if (!string.IsNullOrWhiteSpace(query.EventType))
        {
            switch (query.EventType.Trim().ToLowerInvariant())
            {
                case "price_drop":
                    dbQuery = dbQuery.Where(x => x.Period.PriceChanged && x.Period.PriceChangePercent.HasValue && x.Period.PriceChangePercent.Value < 0);
                    break;
                case "price_increase":
                    dbQuery = dbQuery.Where(x => x.Period.PriceChanged && x.Period.PriceChangePercent.HasValue && x.Period.PriceChangePercent.Value > 0);
                    break;
                case "out_of_stock":
                    dbQuery = dbQuery.Where(x => x.Period.StockChanged && !x.Period.InStock);
                    break;
                case "restock":
                    dbQuery = dbQuery.Where(x => x.Period.StockChanged && x.Period.InStock);
                    break;
                case "buybox_change":
                    dbQuery = dbQuery.Where(x => x.Period.SellerChanged);
                    break;
            }
        }

        var total = await dbQuery.LongCountAsync(cancellationToken);

        var rows = await dbQuery
            .OrderByDescending(x => x.Period.StartedAt)
            .ThenByDescending(x => x.Period.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(x =>
        {
            decimal? price = x.Period.Price.HasValue
                ? ExchangeRateHelper.Convert(x.Period.Price.Value, x.Period.Currency, targetCurrency)
                : null;
            decimal? previousPrice = x.Period.PreviousPrice.HasValue
                ? ExchangeRateHelper.Convert(x.Period.PreviousPrice.Value, x.Period.Currency, targetCurrency)
                : null;

            var eventTypes = MarketEventClassifier.Classify(
                x.Period.PriceChanged,
                x.Period.PriceChangePercent,
                x.Period.StockChanged,
                x.Period.InStock,
                x.Period.SellerChanged);

            return new MarketChangeEventDto(
                x.Period.Id,
                x.Listing.Id,
                x.Listing.CanonicalProductId,
                x.Canonical?.MasterSku,
                x.Canonical?.Title ?? x.Listing.RawTitle,
                x.Canonical?.Brand ?? x.Listing.RawBrand,
                x.Store.Id,
                x.Store.Name,
                x.Store.CountryCode,
                x.Listing.StoreSku,
                x.Listing.Url,
                x.Period.StartedAt,
                targetCurrency,
                price,
                previousPrice,
                x.Period.PriceChangePercent,
                x.Period.InStock,
                x.Period.SellerName,
                x.Period.PreviousSellerName,
                x.Period.IsFirstParty,
                x.Period.PriceChanged,
                x.Period.StockChanged,
                x.Period.SellerChanged,
                eventTypes);
        }).ToList();

        return new PagedResult<MarketChangeEventDto>(items, total, page, pageSize);
    }

    public async Task<PagedResult<PriceDisparityItemDto>> GetPriceDisparityAsync(
        PriceDisparityQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 100 ? 20 : query.PageSize;
        var minStores = Math.Max(2, query.MinStores);
        var targetCurrency = NormalizeCurrency(query.Currency);
        var countryCodes = ParseCountryCodes(query.Country);

        var listingsQuery = from l in dbContext.StoreListings.AsNoTracking()
                            join c in dbContext.CanonicalProducts.AsNoTracking() on l.CanonicalProductId equals c.Id
                            join s in dbContext.Stores.AsNoTracking() on l.StoreId equals s.Id
                            where c.Status == CanonicalProductStatus.Active
                                  && l.InStock
                                  && l.CurrentPriceUsd.HasValue
                                  && l.CurrentPriceUsd.Value > 0
                            select new { Listing = l, Canonical = c, Store = s };

        if (countryCodes.Count > 0)
        {
            listingsQuery = listingsQuery.Where(x => countryCodes.Contains(x.Store.CountryCode));
        }

        if (!string.IsNullOrWhiteSpace(query.Brand))
        {
            var brandLower = query.Brand.Trim().ToLower();
            listingsQuery = listingsQuery.Where(x => x.Canonical.Brand != null && x.Canonical.Brand.ToLower() == brandLower);
        }

        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            var catLower = query.Category.Trim().ToLower();
            listingsQuery = listingsQuery.Where(x => x.Canonical.CategoryPath != null && x.Canonical.CategoryPath.ToLower().Contains(catLower));
        }

        var groupedQuery = listingsQuery
            .GroupBy(x => x.Canonical.Id)
            .Select(g => new
            {
                CanonicalId = g.Key,
                StoreCount = g.Select(x => x.Store.Id).Distinct().Count(),
                MinUsd = g.Min(x => x.Listing.CurrentPriceUsd!.Value),
                MaxUsd = g.Max(x => x.Listing.CurrentPriceUsd!.Value)
            })
            .Where(g => g.StoreCount >= minStores && g.MaxUsd > 0)
            .Select(g => new
            {
                g.CanonicalId,
                g.StoreCount,
                SpreadUsd = g.MaxUsd - g.MinUsd,
                DisparityPct = ((g.MaxUsd - g.MinUsd) * 100m) / g.MaxUsd
            });

        if (query.MinDisparityPercent.HasValue)
        {
            var minPct = query.MinDisparityPercent.Value;
            groupedQuery = groupedQuery.Where(g => g.DisparityPct >= minPct);
        }

        var totalCount = await groupedQuery.LongCountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return new PagedResult<PriceDisparityItemDto>([], 0, page, pageSize);
        }

        var pageCanonicalIds = await groupedQuery
            .OrderByDescending(g => g.DisparityPct)
            .ThenByDescending(g => g.SpreadUsd)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(g => g.CanonicalId)
            .ToListAsync(cancellationToken);

        if (pageCanonicalIds.Count == 0)
        {
            return new PagedResult<PriceDisparityItemDto>([], totalCount, page, pageSize);
        }

        var pageListingsQuery = listingsQuery.Where(x => pageCanonicalIds.Contains(x.Canonical.Id));
        var rows = await pageListingsQuery
            .Select(x => new
            {
                CanonicalId = x.Canonical.Id,
                x.Canonical.MasterSku,
                x.Canonical.Title,
                x.Canonical.Brand,
                x.Canonical.CategoryPath,
                StoreId = x.Store.Id,
                StoreName = x.Store.Name,
                x.Store.CountryCode,
                Price = x.Listing.CurrentPrice!.Value,
                x.Listing.Currency
            })
            .ToListAsync(cancellationToken);

        var itemsById = new Dictionary<Guid, PriceDisparityItemDto>(pageCanonicalIds.Count);

        foreach (var group in rows.GroupBy(r => r.CanonicalId))
        {
            var entries = group
                .Select(r => new
                {
                    r.MasterSku,
                    r.Title,
                    r.Brand,
                    r.CategoryPath,
                    r.StoreId,
                    r.StoreName,
                    r.CountryCode,
                    ConvertedPrice = ExchangeRateHelper.Convert(r.Price, r.Currency, targetCurrency)
                })
                .ToList();

            var distinctStores = entries.Select(e => e.StoreId).Distinct().Count();
            var lowest = entries.OrderBy(e => e.ConvertedPrice).First();
            var highest = entries.OrderByDescending(e => e.ConvertedPrice).First();
            var spread = highest.ConvertedPrice - lowest.ConvertedPrice;
            var disparityPercent = highest.ConvertedPrice > 0
                ? Math.Round((spread / highest.ConvertedPrice) * 100m, 2)
                : 0m;

            var countries = entries
                .Select(e => e.CountryCode)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                .ToList();

            itemsById[group.Key] = new PriceDisparityItemDto(
                group.Key,
                lowest.MasterSku,
                lowest.Title,
                lowest.Brand,
                lowest.CategoryPath,
                targetCurrency,
                lowest.ConvertedPrice,
                highest.ConvertedPrice,
                spread,
                disparityPercent,
                distinctStores,
                lowest.StoreName,
                lowest.CountryCode,
                highest.StoreName,
                highest.CountryCode,
                countries);
        }

        var orderedItems = pageCanonicalIds
            .Where(itemsById.ContainsKey)
            .Select(id => itemsById[id])
            .ToList();

        return new PagedResult<PriceDisparityItemDto>(orderedItems, totalCount, page, pageSize);
    }

    public async Task<PagedResult<BuyBoxLossItemDto>> GetBuyBoxLossesAsync(
        BuyBoxLossesQuery query,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var since = (query.Since ?? now.AddDays(-7)).ToUniversalTime();
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize is < 1 or > 100 ? 50 : query.PageSize;
        var targetCurrency = NormalizeCurrency(query.Currency);
        var countryCodes = ParseCountryCodes(query.Country);

        var dbQuery = from p in dbContext.ListingPricePeriods.AsNoTracking()
                      join l in dbContext.StoreListings.AsNoTracking() on p.StoreListingId equals l.Id
                      join s in dbContext.Stores.AsNoTracking() on l.StoreId equals s.Id
                      join c in dbContext.CanonicalProducts.AsNoTracking() on l.CanonicalProductId equals c.Id into cg
                      from cp in cg.DefaultIfEmpty()
                      where p.SellerChanged
                            && p.PreviousSellerName != null
                            && p.StartedAt >= since
                      select new { Period = p, Listing = l, Store = s, Canonical = cp };

        if (!string.IsNullOrWhiteSpace(query.Seller))
        {
            var sellerLower = query.Seller.Trim().ToLower();
            dbQuery = dbQuery.Where(x =>
                x.Period.PreviousSellerName!.ToLower() == sellerLower &&
                (x.Period.SellerName == null || x.Period.SellerName.ToLower() != sellerLower));
        }

        if (query.FirstPartyLostOnly)
        {
            dbQuery = dbQuery.Where(x =>
                x.Period.IsFirstParty == false &&
                ((x.Store.CrawlerKey.ToLower() == "amazon" && x.Period.PreviousSellerName!.ToLower() == "amazon.ae") ||
                 (x.Store.CrawlerKey.ToLower() == "noon" && x.Period.PreviousSellerName!.ToLower() == "noon") ||
                 (x.Store.CrawlerKey.ToLower() == "sharafdg" && x.Period.PreviousSellerName!.ToLower() == "sharaf dg") ||
                 (x.Store.CrawlerKey.ToLower() == "jarir" && x.Period.PreviousSellerName!.ToLower() == "jarir bookstore") ||
                 (x.Store.CrawlerKey.ToLower() == "extra" && x.Period.PreviousSellerName!.ToLower() == "extra") ||
                 (x.Store.CrawlerKey.ToLower() == "jumbo" && x.Period.PreviousSellerName!.ToLower() == "jumbo electronics") ||
                 (x.Store.CrawlerKey.ToLower() == "carrefour" &&
                    (x.Period.PreviousSellerName!.ToLower() == "carrefour" || x.Period.PreviousSellerName!.ToLower() == "hypermax"))));
        }

        if (countryCodes.Count > 0)
        {
            dbQuery = dbQuery.Where(x => countryCodes.Contains(x.Store.CountryCode));
        }

        if (query.StoreId.HasValue && query.StoreId.Value != Guid.Empty)
        {
            var storeId = query.StoreId.Value;
            dbQuery = dbQuery.Where(x => x.Store.Id == storeId);
        }

        if (!string.IsNullOrWhiteSpace(query.Brand))
        {
            var brandLower = query.Brand.Trim().ToLower();
            dbQuery = dbQuery.Where(x =>
                ((x.Canonical != null && x.Canonical.Brand != null ? x.Canonical.Brand : x.Listing.RawBrand) ?? "").ToLower() == brandLower);
        }

        var total = await dbQuery.LongCountAsync(cancellationToken);

        var rows = await dbQuery
            .OrderByDescending(x => x.Period.StartedAt)
            .ThenByDescending(x => x.Period.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(x =>
        {
            decimal? price = x.Period.Price.HasValue
                ? ExchangeRateHelper.Convert(x.Period.Price.Value, x.Period.Currency, targetCurrency)
                : null;
            decimal? previousPrice = x.Period.PreviousPrice.HasValue
                ? ExchangeRateHelper.Convert(x.Period.PreviousPrice.Value, x.Period.Currency, targetCurrency)
                : null;

            return new BuyBoxLossItemDto(
                x.Period.Id,
                x.Listing.Id,
                x.Listing.CanonicalProductId,
                x.Canonical?.MasterSku,
                x.Canonical?.Title ?? x.Listing.RawTitle,
                x.Canonical?.Brand ?? x.Listing.RawBrand,
                x.Store.Id,
                x.Store.Name,
                x.Store.CountryCode,
                x.Listing.StoreSku,
                x.Listing.Url,
                x.Period.StartedAt,
                x.Period.PreviousSellerName,
                x.Period.SellerName,
                x.Period.IsFirstParty,
                targetCurrency,
                price,
                previousPrice,
                x.Period.PriceChangePercent,
                x.Period.InStock);
        }).ToList();

        return new PagedResult<BuyBoxLossItemDto>(items, total, page, pageSize);
    }

    private static string NormalizeCurrency(string? currency) =>
        string.IsNullOrWhiteSpace(currency) ? "AED" : currency.Trim().ToUpperInvariant();

    private static List<string> ParseCountryCodes(string? country)
    {
        if (string.IsNullOrWhiteSpace(country))
        {
            return [];
        }

        return country
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(c => c.ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
