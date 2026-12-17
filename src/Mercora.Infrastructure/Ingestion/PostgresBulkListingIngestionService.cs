using System.Data;
using Mercora.Application.Abstractions;
using Mercora.Application.Ingestion;
using Mercora.Domain.Common;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NpgsqlTypes;

namespace Mercora.Infrastructure.Ingestion;

public sealed class PostgresBulkListingIngestionService(IConfiguration configuration) : IBulkListingIngestionService
{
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

        foreach (var r in records)
        {
            if (r.CrawledAt.Offset != TimeSpan.Zero)
            {
                throw new ArgumentException($"Crawl timestamp for SKU {r.StoreSku} must be UTC.");
            }
        }

        var dedupedRecords = records
            .GroupBy(r => (r.StoreId, r.StoreSku))
            .Select(g => g.OrderByDescending(r => r.CrawledAt).First())
            .ToList();

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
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
                current_price numeric(12,2),
                original_price numeric(12,2),
                current_price_usd numeric(12,2),
                original_price_usd numeric(12,2),
                fx_rate_used numeric(12,6),
                in_stock boolean NOT NULL,
                seller_name text,
                is_prime_or_express boolean NOT NULL,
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
                in_stock, seller_name, is_prime_or_express, raw_attributes, crawled_at
            ) FROM STDIN (FORMAT BINARY)
            """,
            cancellationToken))
        {
            foreach (var r in dedupedRecords)
            {
                var currency = string.IsNullOrWhiteSpace(r.Currency) ? "AED" : r.Currency.Trim().ToUpperInvariant();
                var rate = r.FxRateUsed ?? ExchangeRateHelper.GetDefaultFxRate(currency);
                var currentPrice = r.CurrentPrice;
                var originalPrice = r.OriginalPrice;
                var priceUsd = r.CurrentPriceUsd ?? (currentPrice.HasValue ? ExchangeRateHelper.ConvertToUsd(currentPrice.Value, currency, rate) : null);
                var origPriceUsd = r.OriginalPriceUsd ?? (originalPrice.HasValue ? ExchangeRateHelper.ConvertToUsd(originalPrice.Value, currency, rate) : null);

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

                await writer.WriteAsync(currency, NpgsqlDbType.Varchar, cancellationToken);

                if (currentPrice.HasValue)
                {
                    await writer.WriteAsync(currentPrice.Value, NpgsqlDbType.Numeric, cancellationToken);
                }
                else
                {
                    await writer.WriteNullAsync(cancellationToken);
                }

                if (originalPrice.HasValue)
                {
                    await writer.WriteAsync(originalPrice.Value, NpgsqlDbType.Numeric, cancellationToken);
                }
                else
                {
                    await writer.WriteNullAsync(cancellationToken);
                }

                if (priceUsd.HasValue)
                {
                    await writer.WriteAsync(priceUsd.Value, NpgsqlDbType.Numeric, cancellationToken);
                }
                else
                {
                    await writer.WriteNullAsync(cancellationToken);
                }

                if (origPriceUsd.HasValue)
                {
                    await writer.WriteAsync(origPriceUsd.Value, NpgsqlDbType.Numeric, cancellationToken);
                }
                else
                {
                    await writer.WriteNullAsync(cancellationToken);
                }

                await writer.WriteAsync(rate, NpgsqlDbType.Numeric, cancellationToken);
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
                await writer.WriteAsync("{}", NpgsqlDbType.Jsonb, cancellationToken);
                await writer.WriteAsync(r.CrawledAt.ToUniversalTime(), NpgsqlDbType.TimestampTz, cancellationToken);
            }

            await writer.CompleteAsync(cancellationToken);
        }

        int insertedCount = 0;
        int updatedCount = 0;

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
                    seller_name = EXCLUDED.seller_name,
                    is_prime_or_express = EXCLUDED.is_prime_or_express,
                    raw_attributes = EXCLUDED.raw_attributes,
                    last_crawled_at = EXCLUDED.last_crawled_at,
                    updated_at = EXCLUDED.last_crawled_at
                RETURNING (xmax = 0) AS is_inserted
            )
            SELECT
                COALESCE(COUNT(*) FILTER (WHERE is_inserted), 0) AS inserted_count,
                COALESCE(COUNT(*) FILTER (WHERE NOT is_inserted), 0) AS updated_count
            FROM upserted;
            """, connection, transaction))
        {
            await using var reader = await upsertCmd.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                insertedCount = Convert.ToInt32(reader["inserted_count"]);
                updatedCount = Convert.ToInt32(reader["updated_count"]);
            }
        }

        int confirmedCount = 0;
        await using (var confirmCmd = new NpgsqlCommand(
            """
            WITH confirmed AS (
                UPDATE listing_price_periods lpp
                SET last_confirmed_at = s.crawled_at
                FROM store_listings sl
                JOIN temp_staging_listings s ON s.store_id = sl.store_id AND s.store_sku = sl.store_sku
                WHERE lpp.store_listing_id = sl.id
                  AND lpp.is_current = true
                  AND s.current_price IS NOT NULL
                  AND lpp.price = s.current_price
                  AND lpp.currency = s.currency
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
            WITH closed AS (
                UPDATE listing_price_periods lpp
                SET is_current = false, ended_at = s.crawled_at
                FROM store_listings sl
                JOIN temp_staging_listings s ON s.store_id = sl.store_id AND s.store_sku = sl.store_sku
                WHERE lpp.store_listing_id = sl.id
                  AND lpp.is_current = true
                  AND s.current_price IS NOT NULL
                  AND (lpp.price <> s.current_price OR lpp.currency <> s.currency)
                RETURNING lpp.store_listing_id, lpp.price AS old_price, lpp.price_usd AS old_price_usd
            )
            SELECT store_listing_id, old_price, old_price_usd FROM closed;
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
                    fx_rate_used, discount_percent, in_stock, seller_name, started_at, last_confirmed_at,
                    ended_at, previous_price, previous_price_usd, price_change_percent, is_current
                )
                SELECT
                    sl.id,
                    s.currency,
                    s.current_price,
                    s.original_price,
                    s.current_price_usd,
                    s.original_price_usd,
                    s.fx_rate_used,
                    CASE 
                        WHEN s.original_price IS NOT NULL AND s.original_price > 0 AND s.original_price >= s.current_price 
                        THEN ROUND(((s.original_price - s.current_price) / s.original_price) * 100, 2)
                        ELSE NULL
                    END,
                    s.in_stock,
                    s.seller_name,
                    s.crawled_at,
                    s.crawled_at,
                    NULL,
                    tcp.old_price,
                    tcp.old_price_usd,
                    CASE
                        WHEN tcp.old_price > 0
                        THEN ROUND(((s.current_price - tcp.old_price) / tcp.old_price) * 100, 2)
                        ELSE NULL
                    END,
                    true
                FROM temp_changed_periods tcp
                JOIN store_listings sl ON sl.id = tcp.store_listing_id
                JOIN temp_staging_listings s ON s.store_id = sl.store_id AND s.store_sku = sl.store_sku
                RETURNING id
            )
            SELECT COUNT(*) FROM inserted_periods;
            """, connection, transaction))
        {
            newPeriodsCount += Convert.ToInt32(await insertChangedCmd.ExecuteScalarAsync(cancellationToken) ?? 0);
        }

        await using (var insertInitialCmd = new NpgsqlCommand(
            """
            WITH initial_periods AS (
                INSERT INTO listing_price_periods (
                    store_listing_id, currency, price, original_price, price_usd, original_price_usd,
                    fx_rate_used, discount_percent, in_stock, seller_name, started_at, last_confirmed_at,
                    ended_at, previous_price, previous_price_usd, price_change_percent, is_current
                )
                SELECT
                    sl.id,
                    s.currency,
                    s.current_price,
                    s.original_price,
                    s.current_price_usd,
                    s.original_price_usd,
                    s.fx_rate_used,
                    CASE 
                        WHEN s.original_price IS NOT NULL AND s.original_price > 0 AND s.original_price >= s.current_price 
                        THEN ROUND(((s.original_price - s.current_price) / s.original_price) * 100, 2)
                        ELSE NULL
                    END,
                    s.in_stock,
                    s.seller_name,
                    s.crawled_at,
                    s.crawled_at,
                    NULL,
                    NULL,
                    NULL,
                    NULL,
                    true
                FROM store_listings sl
                JOIN temp_staging_listings s ON s.store_id = sl.store_id AND s.store_sku = sl.store_sku
                WHERE s.current_price IS NOT NULL
                  AND NOT EXISTS (
                      SELECT 1 FROM listing_price_periods p
                      WHERE p.store_listing_id = sl.id
                  )
                RETURNING id
            )
            SELECT COUNT(*) FROM initial_periods;
            """, connection, transaction))
        {
            newPeriodsCount += Convert.ToInt32(await insertInitialCmd.ExecuteScalarAsync(cancellationToken) ?? 0);
        }

        await transaction.CommitAsync(cancellationToken);

        return new BulkListingIngestionResult(
            TotalProcessed: records.Count,
            NewListingsCreated: insertedCount,
            ExistingListingsUpdated: updatedCount,
            PricesConfirmed: confirmedCount,
            PricePeriodsOpened: newPeriodsCount);
    }
}
