using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Mercora.Application.Abstractions;
using Mercora.Application.Exports;
using Mercora.Application.Market;
using Mercora.Domain.Common;
using Mercora.Domain.Enums;
using Mercora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Exports;

public sealed class PostgresDataExportService(
    AppDbContext dbContext,
    TimeProvider timeProvider) : IDataExportService
{
    private static readonly byte[] NewLineByte = [(byte)'\n'];

    private static readonly string[] CatalogHeaders =
    [
        "canonical_product_id", "master_sku", "title", "brand", "model",
        "ean_or_upc", "mpn", "category_path", "store_id", "store_name",
        "country_code", "store_sku", "url", "currency", "price",
        "original_price", "in_stock", "seller_name", "is_prime_or_express", "last_crawled_at"
    ];

    private static readonly string[] ChangesHeaders =
    [
        "period_id", "occurred_at", "event_types", "canonical_product_id", "master_sku",
        "product_title", "brand", "store_id", "store_name", "country_code",
        "store_sku", "url", "currency", "price", "previous_price",
        "price_change_percent", "in_stock", "seller_name", "previous_seller_name", "is_first_party"
    ];

    public async Task WriteCatalogExportAsync(
        CatalogExportQuery query,
        Stream outputStream,
        CancellationToken cancellationToken = default)
    {
        var isNdjson = string.Equals(query.Format, "ndjson", StringComparison.OrdinalIgnoreCase);
        var limit = query.Limit is < 1 or > 50000 ? 10000 : query.Limit;
        var targetCurrency = NormalizeCurrency(query.Currency);
        var countryCodes = ParseCountryCodes(query.Country);

        var dbQuery = from l in dbContext.StoreListings.AsNoTracking()
                      join c in dbContext.CanonicalProducts.AsNoTracking() on l.CanonicalProductId equals c.Id
                      join s in dbContext.Stores.AsNoTracking() on l.StoreId equals s.Id
                      where c.Status == CanonicalProductStatus.Active
                      select new { Listing = l, Canonical = c, Store = s };

        if (query.InStockOnly)
        {
            dbQuery = dbQuery.Where(x => x.Listing.InStock);
        }

        if (countryCodes.Count > 0)
        {
            dbQuery = dbQuery.Where(x => countryCodes.Contains(x.Store.CountryCode));
        }

        if (!string.IsNullOrWhiteSpace(query.Brand))
        {
            var brandLower = query.Brand.Trim().ToLower();
            dbQuery = dbQuery.Where(x => x.Canonical.Brand != null && x.Canonical.Brand.ToLower() == brandLower);
        }

        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            var catLower = query.Category.Trim().ToLower();
            dbQuery = dbQuery.Where(x => x.Canonical.CategoryPath != null && x.Canonical.CategoryPath.ToLower().Contains(catLower));
        }

        var ordered = dbQuery
            .OrderByDescending(x => x.Listing.LastCrawledAt)
            .Take(limit);

        if (isNdjson)
        {
            var buffer = new ArrayBufferWriter<byte>(1024);
            using var jw = new Utf8JsonWriter(buffer);

            await foreach (var x in ordered.AsAsyncEnumerable().WithCancellation(cancellationToken))
            {
                decimal? price = x.Listing.CurrentPrice.HasValue
                    ? ExchangeRateHelper.Convert(x.Listing.CurrentPrice.Value, x.Listing.Currency, targetCurrency)
                    : null;
                decimal? origPrice = x.Listing.OriginalPrice.HasValue
                    ? ExchangeRateHelper.Convert(x.Listing.OriginalPrice.Value, x.Listing.Currency, targetCurrency)
                    : null;

                buffer.Clear();
                jw.Reset(buffer);
                jw.WriteStartObject();
                jw.WriteString("canonical_product_id", x.Canonical.Id);
                jw.WriteString("master_sku", x.Canonical.MasterSku);
                jw.WriteString("title", x.Canonical.Title);
                WriteNullableString(jw, "brand", x.Canonical.Brand);
                WriteNullableString(jw, "model", x.Canonical.Model);
                WriteNullableString(jw, "ean_or_upc", x.Canonical.EanOrUpc);
                WriteNullableString(jw, "mpn", x.Canonical.Mpn);
                WriteNullableString(jw, "category_path", x.Canonical.CategoryPath);
                jw.WriteString("store_id", x.Store.Id);
                jw.WriteString("store_name", x.Store.Name);
                jw.WriteString("country_code", x.Store.CountryCode);
                jw.WriteString("store_sku", x.Listing.StoreSku);
                jw.WriteString("url", x.Listing.Url);
                jw.WriteString("currency", targetCurrency);
                WriteNullableNumber(jw, "price", price);
                WriteNullableNumber(jw, "original_price", origPrice);
                jw.WriteBoolean("in_stock", x.Listing.InStock);
                WriteNullableString(jw, "seller_name", x.Listing.SellerName);
                jw.WriteBoolean("is_prime_or_express", x.Listing.IsPrimeOrExpress);
                jw.WriteString("last_crawled_at", x.Listing.LastCrawledAt);
                jw.WriteEndObject();
                jw.Flush();

                await outputStream.WriteAsync(buffer.WrittenMemory, cancellationToken);
                await outputStream.WriteAsync(NewLineByte, cancellationToken);
            }

            await outputStream.FlushAsync(cancellationToken);
            return;
        }

        await using var writer = new StreamWriter(outputStream, new UTF8Encoding(false), bufferSize: 16384, leaveOpen: true);
        await writer.WriteLineAsync(string.Join(",", CatalogHeaders));

        await foreach (var x in ordered.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            decimal? price = x.Listing.CurrentPrice.HasValue
                ? ExchangeRateHelper.Convert(x.Listing.CurrentPrice.Value, x.Listing.Currency, targetCurrency)
                : null;
            decimal? origPrice = x.Listing.OriginalPrice.HasValue
                ? ExchangeRateHelper.Convert(x.Listing.OriginalPrice.Value, x.Listing.Currency, targetCurrency)
                : null;

            var csvLine = CsvFormattingHelper.JoinRow(
                x.Canonical.Id.ToString(),
                x.Canonical.MasterSku,
                x.Canonical.Title,
                x.Canonical.Brand,
                x.Canonical.Model,
                x.Canonical.EanOrUpc,
                x.Canonical.Mpn,
                x.Canonical.CategoryPath,
                x.Store.Id.ToString(),
                x.Store.Name,
                x.Store.CountryCode,
                x.Listing.StoreSku,
                x.Listing.Url,
                targetCurrency,
                FormatDecimal(price),
                FormatDecimal(origPrice),
                x.Listing.InStock ? "true" : "false",
                x.Listing.SellerName,
                x.Listing.IsPrimeOrExpress ? "true" : "false",
                x.Listing.LastCrawledAt.ToString("O", CultureInfo.InvariantCulture));
            await writer.WriteLineAsync(csvLine);
        }

        await writer.FlushAsync(cancellationToken);
    }

    public async Task WriteMarketChangesExportAsync(
        MarketChangesExportQuery query,
        Stream outputStream,
        CancellationToken cancellationToken = default)
    {
        var isNdjson = string.Equals(query.Format, "ndjson", StringComparison.OrdinalIgnoreCase);
        var limit = query.Limit is < 1 or > 50000 ? 10000 : query.Limit;
        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var since = (query.Since ?? now.AddHours(-24)).ToUniversalTime();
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

        if (!string.IsNullOrWhiteSpace(query.Brand))
        {
            var brandLower = query.Brand.Trim().ToLower();
            dbQuery = dbQuery.Where(x =>
                ((x.Canonical != null && x.Canonical.Brand != null ? x.Canonical.Brand : x.Listing.RawBrand) ?? "").ToLower() == brandLower);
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

        var ordered = dbQuery
            .OrderByDescending(x => x.Period.StartedAt)
            .ThenByDescending(x => x.Period.Id)
            .Take(limit);

        if (isNdjson)
        {
            var buffer = new ArrayBufferWriter<byte>(1024);
            using var jw = new Utf8JsonWriter(buffer);

            await foreach (var x in ordered.AsAsyncEnumerable().WithCancellation(cancellationToken))
            {
                decimal? price = x.Period.Price.HasValue
                    ? ExchangeRateHelper.Convert(x.Period.Price.Value, x.Period.Currency, targetCurrency)
                    : null;
                decimal? prevPrice = x.Period.PreviousPrice.HasValue
                    ? ExchangeRateHelper.Convert(x.Period.PreviousPrice.Value, x.Period.Currency, targetCurrency)
                    : null;
                var eventTypes = MarketEventClassifier.Classify(
                    x.Period.PriceChanged,
                    x.Period.PriceChangePercent,
                    x.Period.StockChanged,
                    x.Period.InStock,
                    x.Period.SellerChanged);

                buffer.Clear();
                jw.Reset(buffer);
                jw.WriteStartObject();
                jw.WriteNumber("period_id", x.Period.Id);
                jw.WriteString("occurred_at", x.Period.StartedAt);
                jw.WriteStartArray("event_types");
                foreach (var et in eventTypes)
                {
                    jw.WriteStringValue(et);
                }

                jw.WriteEndArray();
                if (x.Listing.CanonicalProductId.HasValue)
                {
                    jw.WriteString("canonical_product_id", x.Listing.CanonicalProductId.Value);
                }
                else
                {
                    jw.WriteNull("canonical_product_id");
                }

                WriteNullableString(jw, "master_sku", x.Canonical?.MasterSku);
                jw.WriteString("product_title", x.Canonical?.Title ?? x.Listing.RawTitle);
                WriteNullableString(jw, "brand", x.Canonical?.Brand ?? x.Listing.RawBrand);
                jw.WriteString("store_id", x.Store.Id);
                jw.WriteString("store_name", x.Store.Name);
                jw.WriteString("country_code", x.Store.CountryCode);
                jw.WriteString("store_sku", x.Listing.StoreSku);
                jw.WriteString("url", x.Listing.Url);
                jw.WriteString("currency", targetCurrency);
                WriteNullableNumber(jw, "price", price);
                WriteNullableNumber(jw, "previous_price", prevPrice);
                WriteNullableNumber(jw, "price_change_percent", x.Period.PriceChangePercent);
                jw.WriteBoolean("in_stock", x.Period.InStock);
                WriteNullableString(jw, "seller_name", x.Period.SellerName);
                WriteNullableString(jw, "previous_seller_name", x.Period.PreviousSellerName);
                if (x.Period.IsFirstParty.HasValue)
                {
                    jw.WriteBoolean("is_first_party", x.Period.IsFirstParty.Value);
                }
                else
                {
                    jw.WriteNull("is_first_party");
                }

                jw.WriteEndObject();
                jw.Flush();

                await outputStream.WriteAsync(buffer.WrittenMemory, cancellationToken);
                await outputStream.WriteAsync(NewLineByte, cancellationToken);
            }

            await outputStream.FlushAsync(cancellationToken);
            return;
        }

        await using var writer = new StreamWriter(outputStream, new UTF8Encoding(false), bufferSize: 16384, leaveOpen: true);
        await writer.WriteLineAsync(string.Join(",", ChangesHeaders));

        await foreach (var x in ordered.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            decimal? price = x.Period.Price.HasValue
                ? ExchangeRateHelper.Convert(x.Period.Price.Value, x.Period.Currency, targetCurrency)
                : null;
            decimal? prevPrice = x.Period.PreviousPrice.HasValue
                ? ExchangeRateHelper.Convert(x.Period.PreviousPrice.Value, x.Period.Currency, targetCurrency)
                : null;
            var eventTypes = MarketEventClassifier.Classify(
                x.Period.PriceChanged,
                x.Period.PriceChangePercent,
                x.Period.StockChanged,
                x.Period.InStock,
                x.Period.SellerChanged);

            var csvLine = CsvFormattingHelper.JoinRow(
                x.Period.Id.ToString(CultureInfo.InvariantCulture),
                x.Period.StartedAt.ToString("O", CultureInfo.InvariantCulture),
                string.Join("|", eventTypes),
                x.Listing.CanonicalProductId?.ToString(),
                x.Canonical?.MasterSku,
                x.Canonical?.Title ?? x.Listing.RawTitle,
                x.Canonical?.Brand ?? x.Listing.RawBrand,
                x.Store.Id.ToString(),
                x.Store.Name,
                x.Store.CountryCode,
                x.Listing.StoreSku,
                x.Listing.Url,
                targetCurrency,
                FormatDecimal(price),
                FormatDecimal(prevPrice),
                FormatDecimal(x.Period.PriceChangePercent),
                x.Period.InStock ? "true" : "false",
                x.Period.SellerName,
                x.Period.PreviousSellerName,
                x.Period.IsFirstParty.HasValue ? (x.Period.IsFirstParty.Value ? "true" : "false") : null);
            await writer.WriteLineAsync(csvLine);
        }

        await writer.FlushAsync(cancellationToken);
    }

    private static void WriteNullableString(Utf8JsonWriter jw, string name, string? value)
    {
        if (value is null)
        {
            jw.WriteNull(name);
        }
        else
        {
            jw.WriteString(name, value);
        }
    }

    private static void WriteNullableNumber(Utf8JsonWriter jw, string name, decimal? value)
    {
        if (value.HasValue)
        {
            jw.WriteNumber(name, value.Value);
        }
        else
        {
            jw.WriteNull(name);
        }
    }

    private static string? FormatDecimal(decimal? value) =>
        value?.ToString(CultureInfo.InvariantCulture);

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
