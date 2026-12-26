using System.Data;
using System.Text.Json;
using Mercora.Application.Abstractions;
using Mercora.Application.Ingestion;
using Mercora.Domain.Common;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NpgsqlTypes;

namespace Mercora.Infrastructure.Ingestion;

public sealed class PostgresBulkListingIngestionService(IConfiguration configuration) : IBulkListingIngestionService
{
    private const int MaxStoreSkuLength = 100;
    private const int MaxRawTitleLength = 1000;
    private const int MaxRawBrandLength = 150;
    private const int MaxSellerNameLength = 255;

    private readonly string _connectionString = configuration.GetConnectionString("Postgres")
        ?? throw new InvalidOperationException("Connection string 'Postgres' is not configured.");

    public async Task<BulkListingIngestionResult> IngestBatchAsync(
        IReadOnlyList<ScrapedListingRecord> records,
        CancellationToken cancellationToken = default)
    {
        if (records.Count == 0)
        {
            return new BulkListingIngestionResult(0, 0, 0, 0, 0);
        }

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var storesById = await LoadStoresAsync(connection, cancellationToken);

        var quarantined = new List<QuarantinedListingRecord>();
        var sanitized = new List<SanitizedListingRow>(records.Count);

        foreach (var r in records)
        {
            if (r.StoreId == Guid.Empty || !storesById.TryGetValue(r.StoreId, out var storeInfo))
            {
                quarantined.Add(new QuarantinedListingRecord(r, "UnknownStoreId"));
                continue;
            }

            if (string.IsNullOrWhiteSpace(r.StoreSku))
            {
                quarantined.Add(new QuarantinedListingRecord(r, "MissingStoreSku"));
                continue;
            }

            if (string.IsNullOrWhiteSpace(r.Url))
            {
                quarantined.Add(new QuarantinedListingRecord(r, "MissingUrl"));
                continue;
            }

            if (string.IsNullOrWhiteSpace(r.RawTitle))
            {
                quarantined.Add(new QuarantinedListingRecord(r, "MissingRawTitle"));
                continue;
            }

            if (r.CrawledAt == default)
            {
                quarantined.Add(new QuarantinedListingRecord(r, "MissingCrawledAt"));
                continue;
            }

            sanitized.Add(SanitizeRecord(r, storeInfo.CrawlerKey, storeInfo.Currency));
        }

        var dedupedRecords = sanitized
            .GroupBy(r => (r.StoreId, r.StoreSku))
            .Select(g => g.OrderByDescending(r => r.CrawledAt).First())
            .ToList();

        if (dedupedRecords.Count == 0)
        {
            return new BulkListingIngestionResult(
                TotalProcessed: records.Count,
                NewListingsCreated: 0,
                ExistingListingsUpdated: 0,
                PricesConfirmed: 0,
                PricePeriodsOpened: 0,
                QuarantinedCount: quarantined.Count,
                QuarantinedRecords: quarantined.Count > 0 ? quarantined : null,
                StaleSkippedCount: 0);
        }

        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        await using (var createCmd = new NpgsqlCommand(
            """
            CREATE TEMP TABLE temp_staging_listings (
                store_id uuid NOT NULL,
                store_sku text COLLATE "C" NOT NULL,
                url text NOT NULL,
                raw_title text NOT NULL,
                raw_brand text,
                currency varchar(3) NOT NULL,
                current_price numeric(14,3),
                original_price numeric(14,3),
                current_price_usd numeric(14,3),
                original_price_usd numeric(14,3),
                fx_rate_used numeric(12,6),
                in_stock boolean NOT NULL,
                seller_name text,
                is_prime_or_express boolean NOT NULL,
                is_first_party boolean,
                raw_attributes jsonb NOT NULL,
                crawled_at timestamptz NOT NULL,
                PRIMARY KEY (store_id, store_sku)
            ) ON COMMIT DROP;
            """, connection, transaction))
        {
            await createCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var writer = await connection.BeginBinaryImportAsync(
            """
            COPY temp_staging_listings (
                store_id, store_sku, url, raw_title, raw_brand, currency,
                current_price, original_price, current_price_usd, original_price_usd, fx_rate_used,
                in_stock, seller_name, is_prime_or_express, is_first_party, raw_attributes, crawled_at
            ) FROM STDIN (FORMAT BINARY)
            """,
            cancellationToken))
        {
            foreach (var r in dedupedRecords)
            {
                await writer.StartRowAsync(cancellationToken);
                await writer.WriteAsync(r.StoreId, NpgsqlDbType.Uuid, cancellationToken);
                await writer.WriteAsync(r.StoreSku, NpgsqlDbType.Text, cancellationToken);
                await writer.WriteAsync(r.Url, NpgsqlDbType.Text, cancellationToken);
                await writer.WriteAsync(r.RawTitle, NpgsqlDbType.Text, cancellationToken);

                if (r.RawBrand is null)
                {
                    await writer.WriteNullAsync(cancellationToken);
                }
                else
                {
                    await writer.WriteAsync(r.RawBrand, NpgsqlDbType.Text, cancellationToken);
                }

                await writer.WriteAsync(r.Currency, NpgsqlDbType.Varchar, cancellationToken);

                if (r.CurrentPrice.HasValue)
                {
                    await writer.WriteAsync(r.CurrentPrice.Value, NpgsqlDbType.Numeric, cancellationToken);
                }
                else
                {
                    await writer.WriteNullAsync(cancellationToken);
                }

                if (r.OriginalPrice.HasValue)
                {
                    await writer.WriteAsync(r.OriginalPrice.Value, NpgsqlDbType.Numeric, cancellationToken);
                }
                else
                {
                    await writer.WriteNullAsync(cancellationToken);
                }

                if (r.CurrentPriceUsd.HasValue)
                {
                    await writer.WriteAsync(r.CurrentPriceUsd.Value, NpgsqlDbType.Numeric, cancellationToken);
                }
                else
                {
                    await writer.WriteNullAsync(cancellationToken);
                }

                if (r.OriginalPriceUsd.HasValue)
                {
                    await writer.WriteAsync(r.OriginalPriceUsd.Value, NpgsqlDbType.Numeric, cancellationToken);
                }
                else
                {
                    await writer.WriteNullAsync(cancellationToken);
                }

                await writer.WriteAsync(r.FxRateUsed, NpgsqlDbType.Numeric, cancellationToken);
                await writer.WriteAsync(r.InStock, NpgsqlDbType.Boolean, cancellationToken);

                if (r.SellerName is null)
                {
                    await writer.WriteNullAsync(cancellationToken);
                }
                else
                {
                    await writer.WriteAsync(r.SellerName, NpgsqlDbType.Text, cancellationToken);
                }

                await writer.WriteAsync(r.IsPrimeOrExpress, NpgsqlDbType.Boolean, cancellationToken);

                if (r.IsFirstParty.HasValue)
                {
                    await writer.WriteAsync(r.IsFirstParty.Value, NpgsqlDbType.Boolean, cancellationToken);
                }
                else
                {
                    await writer.WriteNullAsync(cancellationToken);
                }

                await writer.WriteAsync(r.RawAttributesJson, NpgsqlDbType.Jsonb, cancellationToken);
                await writer.WriteAsync(r.CrawledAt, NpgsqlDbType.TimestampTz, cancellationToken);
            }

            await writer.CompleteAsync(cancellationToken);
        }

        int insertedCount = 0;
        int updatedCount = 0;

        await using (var createAppliedCmd = new NpgsqlCommand(
            """
            CREATE TEMP TABLE temp_applied_listings (
                store_listing_id uuid PRIMARY KEY,
                store_id uuid NOT NULL,
                store_sku text COLLATE "C" NOT NULL,
                is_inserted boolean NOT NULL
            ) ON COMMIT DROP;
            """, connection, transaction))
        {
            await createAppliedCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var upsertCmd = new NpgsqlCommand(
            """
            WITH upserted AS (
                INSERT INTO store_listings (
                    id, store_id, store_sku, url, raw_title, raw_brand,
                    currency, current_price, original_price, current_price_usd, original_price_usd,
                    in_stock, seller_name, is_prime_or_express, match_status, raw_attributes,
                    last_crawled_at, created_at, updated_at
                )
                SELECT
                    gen_random_uuid(), s.store_id, s.store_sku, s.url, s.raw_title, s.raw_brand,
                    s.currency, s.current_price, s.original_price, s.current_price_usd, s.original_price_usd,
                    s.in_stock, s.seller_name, s.is_prime_or_express, 'Pending', s.raw_attributes,
                    s.crawled_at, s.crawled_at, s.crawled_at
                FROM temp_staging_listings s
                ON CONFLICT (store_id, store_sku)
                DO UPDATE SET
                    url = EXCLUDED.url,
                    raw_title = EXCLUDED.raw_title,
                    raw_brand = COALESCE(EXCLUDED.raw_brand, store_listings.raw_brand),
                    currency = EXCLUDED.currency,
                    current_price = EXCLUDED.current_price,
                    original_price = EXCLUDED.original_price,
                    current_price_usd = EXCLUDED.current_price_usd,
                    original_price_usd = EXCLUDED.original_price_usd,
                    in_stock = EXCLUDED.in_stock,
                    seller_name = CASE
                        WHEN EXCLUDED.in_stock = false THEN EXCLUDED.seller_name
                        ELSE COALESCE(EXCLUDED.seller_name, store_listings.seller_name)
                    END,
                    is_prime_or_express = EXCLUDED.is_prime_or_express,
                    raw_attributes = EXCLUDED.raw_attributes,
                    last_crawled_at = EXCLUDED.last_crawled_at,
                    updated_at = EXCLUDED.last_crawled_at
                WHERE EXCLUDED.last_crawled_at >= store_listings.last_crawled_at
                RETURNING id, store_id, store_sku, (xmax = 0) AS is_inserted
            ),
            stored AS (
                INSERT INTO temp_applied_listings (store_listing_id, store_id, store_sku, is_inserted)
                SELECT id, store_id, store_sku, is_inserted FROM upserted
                RETURNING is_inserted
            )
            SELECT
                COALESCE(COUNT(*) FILTER (WHERE is_inserted), 0) AS inserted_count,
                COALESCE(COUNT(*) FILTER (WHERE NOT is_inserted), 0) AS updated_count
            FROM stored;
            """, connection, transaction))
        {
            await using var reader = await upsertCmd.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                insertedCount = Convert.ToInt32(reader["inserted_count"]);
                updatedCount = Convert.ToInt32(reader["updated_count"]);
            }
        }

        int staleSkippedCount = dedupedRecords.Count - (insertedCount + updatedCount);

        int confirmedCount = 0;
        await using (var confirmCmd = new NpgsqlCommand(
            """
            WITH evaluated AS (
                SELECT
                    lpp.id,
                    s.crawled_at,
                    s.is_prime_or_express,
                    (lpp.price IS DISTINCT FROM s.current_price OR lpp.currency IS DISTINCT FROM s.currency) AS price_changed,
                    (lpp.in_stock IS DISTINCT FROM s.in_stock) AS stock_changed,
                    (lpp.seller_name IS DISTINCT FROM CASE
                        WHEN s.in_stock = false THEN s.seller_name
                        ELSE COALESCE(s.seller_name, lpp.seller_name)
                    END) AS seller_changed
                FROM listing_price_periods lpp
                JOIN temp_applied_listings tal ON tal.store_listing_id = lpp.store_listing_id
                JOIN temp_staging_listings s ON s.store_id = tal.store_id AND s.store_sku = tal.store_sku
                WHERE lpp.is_current = true
            ),
            confirmed AS (
                UPDATE listing_price_periods lpp
                SET
                    last_confirmed_at = GREATEST(lpp.last_confirmed_at, e.crawled_at),
                    is_prime_or_express = e.is_prime_or_express
                FROM evaluated e
                WHERE lpp.id = e.id
                  AND NOT (e.price_changed OR e.stock_changed OR e.seller_changed)
                RETURNING lpp.id
            )
            SELECT COUNT(*) FROM confirmed;
            """, connection, transaction))
        {
            confirmedCount = Convert.ToInt32(await confirmCmd.ExecuteScalarAsync(cancellationToken) ?? 0);
        }

        await using (var createChangedCmd = new NpgsqlCommand(
            """
            CREATE TEMP TABLE temp_changed_periods ON COMMIT DROP AS
            WITH evaluated AS (
                SELECT
                    lpp.id,
                    lpp.store_listing_id,
                    lpp.started_at,
                    lpp.price AS old_price,
                    lpp.price_usd AS old_price_usd,
                    lpp.seller_name AS old_seller_name,
                    lpp.is_first_party AS old_is_first_party,
                    s.crawled_at,
                    (lpp.price IS DISTINCT FROM s.current_price OR lpp.currency IS DISTINCT FROM s.currency) AS price_changed,
                    (lpp.in_stock IS DISTINCT FROM s.in_stock) AS stock_changed,
                    (lpp.seller_name IS DISTINCT FROM CASE
                        WHEN s.in_stock = false THEN s.seller_name
                        ELSE COALESCE(s.seller_name, lpp.seller_name)
                    END) AS seller_changed
                FROM listing_price_periods lpp
                JOIN temp_applied_listings tal ON tal.store_listing_id = lpp.store_listing_id
                JOIN temp_staging_listings s ON s.store_id = tal.store_id AND s.store_sku = tal.store_sku
                WHERE lpp.is_current = true
            ),
            closed AS (
                UPDATE listing_price_periods lpp
                SET
                    is_current = false,
                    ended_at = GREATEST(e.started_at, e.crawled_at)
                FROM evaluated e
                WHERE lpp.id = e.id
                  AND (e.price_changed OR e.stock_changed OR e.seller_changed)
                RETURNING
                    e.store_listing_id,
                    e.old_price,
                    e.old_price_usd,
                    e.old_seller_name,
                    e.old_is_first_party,
                    e.price_changed,
                    e.stock_changed,
                    e.seller_changed
            )
            SELECT
                store_listing_id,
                old_price,
                old_price_usd,
                old_seller_name,
                old_is_first_party,
                price_changed,
                stock_changed,
                seller_changed
            FROM closed;
            """, connection, transaction))
        {
            await createChangedCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        int newPeriodsCount = 0;

        await using (var insertChangedCmd = new NpgsqlCommand(
            """
            WITH inserted_periods AS (
                INSERT INTO listing_price_periods (
                    store_listing_id, currency, price, original_price, price_usd, original_price_usd,
                    fx_rate_used, discount_percent, in_stock, seller_name, previous_seller_name,
                    is_prime_or_express, is_first_party, started_at, last_confirmed_at,
                    ended_at, previous_price, previous_price_usd, price_change_percent,
                    price_changed, stock_changed, seller_changed, is_current
                )
                SELECT
                    tal.store_listing_id,
                    s.currency,
                    s.current_price,
                    s.original_price,
                    s.current_price_usd,
                    s.original_price_usd,
                    s.fx_rate_used,
                    CASE
                        WHEN s.original_price IS NOT NULL
                         AND s.current_price IS NOT NULL
                         AND s.original_price > 0
                         AND s.original_price > s.current_price
                        THEN ROUND(((s.original_price - s.current_price) / s.original_price) * 100, 2)
                        ELSE NULL
                    END,
                    s.in_stock,
                    CASE
                        WHEN s.in_stock = false THEN s.seller_name
                        ELSE COALESCE(s.seller_name, tcp.old_seller_name)
                    END,
                    CASE
                        WHEN tcp.seller_changed THEN tcp.old_seller_name
                        ELSE NULL
                    END,
                    s.is_prime_or_express,
                    CASE
                        WHEN s.in_stock = false THEN s.is_first_party
                        ELSE COALESCE(s.is_first_party, tcp.old_is_first_party)
                    END,
                    s.crawled_at,
                    s.crawled_at,
                    NULL,
                    CASE
                        WHEN tcp.price_changed THEN tcp.old_price
                        ELSE NULL
                    END,
                    CASE
                        WHEN tcp.price_changed THEN tcp.old_price_usd
                        ELSE NULL
                    END,
                    CASE
                        WHEN tcp.price_changed
                         AND tcp.old_price IS NOT NULL
                         AND tcp.old_price > 0
                         AND s.current_price IS NOT NULL
                        THEN GREATEST(-999999.99, LEAST(999999.99, ROUND(((s.current_price - tcp.old_price) / tcp.old_price) * 100, 2)))
                        ELSE NULL
                    END,
                    tcp.price_changed,
                    tcp.stock_changed,
                    tcp.seller_changed,
                    true
                FROM temp_changed_periods tcp
                JOIN temp_applied_listings tal ON tal.store_listing_id = tcp.store_listing_id
                JOIN temp_staging_listings s ON s.store_id = tal.store_id AND s.store_sku = tal.store_sku
                RETURNING id
            )
            SELECT COUNT(*) FROM inserted_periods;
            """, connection, transaction))
        {
            newPeriodsCount += Convert.ToInt32(await insertChangedCmd.ExecuteScalarAsync(cancellationToken) ?? 0);
        }

        var initialPeriodListingIds = new List<Guid>();
        await using (var insertInitialCmd = new NpgsqlCommand(
            """
            WITH initial_periods AS (
                INSERT INTO listing_price_periods (
                    store_listing_id, currency, price, original_price, price_usd, original_price_usd,
                    fx_rate_used, discount_percent, in_stock, seller_name, previous_seller_name,
                    is_prime_or_express, is_first_party, started_at, last_confirmed_at,
                    ended_at, previous_price, previous_price_usd, price_change_percent,
                    price_changed, stock_changed, seller_changed, is_current
                )
                SELECT
                    tal.store_listing_id,
                    s.currency,
                    s.current_price,
                    s.original_price,
                    s.current_price_usd,
                    s.original_price_usd,
                    s.fx_rate_used,
                    CASE
                        WHEN s.original_price IS NOT NULL
                         AND s.current_price IS NOT NULL
                         AND s.original_price > 0
                         AND s.original_price > s.current_price
                        THEN ROUND(((s.original_price - s.current_price) / s.original_price) * 100, 2)
                        ELSE NULL
                    END,
                    s.in_stock,
                    s.seller_name,
                    NULL,
                    s.is_prime_or_express,
                    s.is_first_party,
                    s.crawled_at,
                    s.crawled_at,
                    NULL,
                    NULL,
                    NULL,
                    NULL,
                    (s.current_price IS NOT NULL),
                    false,
                    false,
                    true
                FROM temp_applied_listings tal
                JOIN temp_staging_listings s ON s.store_id = tal.store_id AND s.store_sku = tal.store_sku
                WHERE NOT EXISTS (
                    SELECT 1 FROM listing_price_periods p
                    WHERE p.store_listing_id = tal.store_listing_id
                      AND p.is_current = true
                )
                RETURNING store_listing_id
            )
            SELECT store_listing_id FROM initial_periods;
            """, connection, transaction))
        {
            await using var reader = await insertInitialCmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                initialPeriodListingIds.Add(reader.GetGuid(0));
            }

            newPeriodsCount += initialPeriodListingIds.Count;
        }

        var affectedCanonicalProductIds = new List<Guid>();
        await using (var affectedCmd = new NpgsqlCommand(
            """
            SELECT DISTINCT sl.canonical_product_id
            FROM store_listings sl
            JOIN temp_applied_listings tal ON tal.store_listing_id = sl.id
            LEFT JOIN temp_changed_periods tcp ON tcp.store_listing_id = tal.store_listing_id
            WHERE sl.canonical_product_id IS NOT NULL
              AND (
                  tcp.store_listing_id IS NOT NULL
                  OR tal.is_inserted = true
                  OR tal.store_listing_id = ANY(@initial_ids)
              );
            """, connection, transaction))
        {
            affectedCmd.Parameters.AddWithValue("initial_ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, initialPeriodListingIds.ToArray());
            await using var reader = await affectedCmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                affectedCanonicalProductIds.Add(reader.GetGuid(0));
            }
        }

        await transaction.CommitAsync(cancellationToken);

        return new BulkListingIngestionResult(
            TotalProcessed: records.Count,
            NewListingsCreated: insertedCount,
            ExistingListingsUpdated: updatedCount,
            PricesConfirmed: confirmedCount,
            PricePeriodsOpened: newPeriodsCount,
            QuarantinedCount: quarantined.Count,
            QuarantinedRecords: quarantined.Count > 0 ? quarantined : null,
            StaleSkippedCount: staleSkippedCount,
            AffectedCanonicalProductIds: affectedCanonicalProductIds.Count > 0 ? affectedCanonicalProductIds : null);
    }

    private static async Task<Dictionary<Guid, (string CrawlerKey, string Currency)>> LoadStoresAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken)
    {
        var stores = new Dictionary<Guid, (string CrawlerKey, string Currency)>();

        await using var cmd = new NpgsqlCommand("SELECT id, crawler_key, currency FROM stores", connection);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetGuid(0);
            var crawlerKey = reader.GetString(1);
            var currency = reader.GetString(2);
            stores[id] = (crawlerKey, currency);
        }

        return stores;
    }

    private static SanitizedListingRow SanitizeRecord(
        ScrapedListingRecord r,
        string crawlerKey,
        string storeCurrency)
    {
        var crawledAtUtc = r.CrawledAt.ToUniversalTime();
        var storeSku = Truncate(r.StoreSku.Trim(), MaxStoreSkuLength);
        var url = r.Url.Trim();
        var rawTitle = Truncate(r.RawTitle.Trim(), MaxRawTitleLength);
        var rawBrand = string.IsNullOrWhiteSpace(r.RawBrand) ? null : Truncate(r.RawBrand.Trim(), MaxRawBrandLength);
        var sellerName = string.IsNullOrWhiteSpace(r.SellerName) ? null : Truncate(r.SellerName.Trim(), MaxSellerNameLength);

        var currency = string.IsNullOrWhiteSpace(r.Currency)
            ? storeCurrency.Trim().ToUpperInvariant()
            : r.Currency.Trim().ToUpperInvariant();
        if (currency.Length > 3)
        {
            currency = currency[..3];
        }

        var (rawAttributesJson, isFirstPartyFromJson) = SanitizeAttributesAndExtractFirstParty(r.RawAttributesJson);
        var isFirstParty = isFirstPartyFromJson ?? InferIsFirstParty(crawlerKey, sellerName);

        var currentPrice = r.CurrentPrice is <= 0 ? null : r.CurrentPrice;
        var originalPrice = r.OriginalPrice;
        var currentPriceUsd = r.CurrentPriceUsd;
        var originalPriceUsd = r.OriginalPriceUsd;
        var inStock = r.InStock;

        if (!currentPrice.HasValue)
        {
            inStock = false;
            originalPrice = null;
            currentPriceUsd = null;
            originalPriceUsd = null;
        }
        else if (originalPrice.HasValue && originalPrice.Value <= currentPrice.Value)
        {
            originalPrice = null;
            originalPriceUsd = null;
        }

        var rate = r.FxRateUsed is > 0 ? r.FxRateUsed.Value : ExchangeRateHelper.GetDefaultFxRate(currency);
        var priceUsd = currentPrice.HasValue
            ? currentPriceUsd ?? ExchangeRateHelper.ConvertToUsd(currentPrice.Value, currency, rate)
            : (decimal?)null;
        var origPriceUsd = originalPrice.HasValue
            ? originalPriceUsd ?? ExchangeRateHelper.ConvertToUsd(originalPrice.Value, currency, rate)
            : (decimal?)null;

        return new SanitizedListingRow(
            r.StoreId,
            storeSku,
            url,
            rawTitle,
            rawBrand,
            currency,
            currentPrice,
            originalPrice,
            priceUsd,
            origPriceUsd,
            rate,
            inStock,
            sellerName,
            r.IsPrimeOrExpress,
            isFirstParty,
            rawAttributesJson,
            crawledAtUtc);
    }

    private static (string Json, bool? IsFirstParty) SanitizeAttributesAndExtractFirstParty(string? rawAttributesJson)
    {
        if (string.IsNullOrWhiteSpace(rawAttributesJson))
        {
            return ("{}", null);
        }

        try
        {
            using var doc = JsonDocument.Parse(rawAttributesJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return ("{}", null);
            }

            bool? isFirstParty = null;
            if (doc.RootElement.TryGetProperty("is_first_party", out var prop) &&
                prop.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                isFirstParty = prop.GetBoolean();
            }

            return (rawAttributesJson.Trim(), isFirstParty);
        }
        catch (JsonException)
        {
            return ("{}", null);
        }
    }

    private static bool? InferIsFirstParty(string crawlerKey, string? sellerName)
    {
        if (string.IsNullOrWhiteSpace(sellerName))
        {
            return null;
        }

        return crawlerKey.Trim().ToLowerInvariant() switch
        {
            "amazon" => string.Equals(sellerName, "Amazon.ae", StringComparison.OrdinalIgnoreCase),
            "noon" => string.Equals(sellerName, "noon", StringComparison.OrdinalIgnoreCase),
            "sharafdg" => string.Equals(sellerName, "Sharaf DG", StringComparison.OrdinalIgnoreCase),
            "jarir" => string.Equals(sellerName, "Jarir Bookstore", StringComparison.OrdinalIgnoreCase),
            "extra" => string.Equals(sellerName, "eXtra", StringComparison.OrdinalIgnoreCase),
            "jumbo" => string.Equals(sellerName, "Jumbo Electronics", StringComparison.OrdinalIgnoreCase),
            "carrefour" => string.Equals(sellerName, "Carrefour", StringComparison.OrdinalIgnoreCase)
                || string.Equals(sellerName, "HyperMax", StringComparison.OrdinalIgnoreCase),
            _ => null
        };
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private sealed record SanitizedListingRow(
        Guid StoreId,
        string StoreSku,
        string Url,
        string RawTitle,
        string? RawBrand,
        string Currency,
        decimal? CurrentPrice,
        decimal? OriginalPrice,
        decimal? CurrentPriceUsd,
        decimal? OriginalPriceUsd,
        decimal FxRateUsed,
        bool InStock,
        string? SellerName,
        bool IsPrimeOrExpress,
        bool? IsFirstParty,
        string RawAttributesJson,
        DateTimeOffset CrawledAt);
}
