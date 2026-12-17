# Mercora Database Design & Architecture Specification

**Version:** 2.0  
**Target Market:** UAE E-Commerce Intelligence (AED)  
**Primary Stores:** Amazon.ae, Noon.com, Sharaf DG, Carrefour UAE  
**Core Moat:** Entity Resolution (Cross-Store Product Matching) + Change-Point Price Tracking  

---

## 1. Executive Summary

Mercora is an enterprise-grade e-commerce data platform providing real-time competitive intelligence, product matching, and price disparity analytics for the UAE retail market.

### Core Problems Solved:
1. **Entity Resolution (Catalog Fragmentation)**: Unifying identical products across competing stores (e.g. Amazon.ae, Noon.com, Sharaf DG) into a single `CanonicalProduct` master SKU, overcoming divergent titles, transliterated Arabic/English text, and store-specific SKUs.
2. **Precise Change-Point Price Tracking**: Avoiding redundant snapshot bloat by using **SCD Type 2 Interval Tracking** (`started_at`, `last_confirmed_at`, `ended_at`). Captures the exact timestamp, magnitude, and duration of discounts and price drops.
3. **Usage-Based Commercial Monetization**: A prepaid credit system supporting packaged subscriptions (e.g., $60 for 10,000 product requests, $300 for 100,000 product requests) with an immutable double-entry ledger.

---

## 2. Architecture & Polyglot Storage Strategy

```mermaid
flowchart TD
    subgraph Crawlers [Scrapy Pipeline]
        Amazon[Amazon.ae Crawler]
        Noon[Noon.com Crawler]
        Sharaf[Sharaf DG Crawler]
    end

    subgraph Messaging
        RedisQueue[(Redis Streams / Queue)]
    end

    subgraph MercoraEngine [Mercora .NET 10 Core]
        IngestionWorker[.NET Ingestion & Matching Worker]
        HttpApi[.NET High-Speed API]
    end

    subgraph StorageTrio [Storage Layer]
        PG[(PostgreSQL 17 - Source of Truth)]
        ES[(Elasticsearch - Fuzzy Matching)]
        RedisCache[(Redis - Sub-millisecond Read Cache)]
    end

    Amazon --> RedisQueue
    Noon --> RedisQueue
    Sharaf --> RedisQueue

    RedisQueue --> IngestionWorker
    IngestionWorker -->|1. Candidate Generation| ES
    IngestionWorker -->|2. Relational Persist & Ledger| PG
    IngestionWorker -->|3. Index Master Products| ES
    IngestionWorker -->|4. Invalidate / Warm Cache| RedisCache

    Client[Client API Request] --> HttpApi
    HttpApi -->|Check & Deduct Credits| PG
    HttpApi -->|Serve Matched View < 1ms| RedisCache
```

- **PostgreSQL 17**: Relational source of truth, catalog graph, ACID credit ledger, and price change history.
- **Elasticsearch**: Inverted index for BM25 fuzzy tokenization and candidate generation during entity resolution.
- **Redis**: High-speed cache for matched JSON product responses (< 1ms latency) and atomic rate limiting.

---

## 3. DBML Schema (for dbdiagram.io)

Copy and paste the block below into [dbdiagram.io](https://dbdiagram.io/d) to view and edit the schema diagram:

```dbml
Project mercora_platform {
  database_type: 'PostgreSQL'
  Note: 'Mercora UAE E-Commerce Intelligence & Entity Resolution DB'
}

Enum match_status_enum {
  PENDING
  AUTO_MATCHED
  CONFIRMED
  MANUAL_REVIEW
  REJECTED
}

Enum match_algorithm_enum {
  EXACT_BARCODE
  SPEC_FINGERPRINT
  AI_EMBEDDING
  MANUAL
}

Enum subscription_tier_enum {
  STARTER_10K
  PRO_100K
  ENTERPRISE
  CUSTOM
}

Enum credit_tx_type_enum {
  PACKAGE_PURCHASE
  API_REQUEST
  MONTHLY_EXPIRATION
  REFUND
  BONUS
}

Table stores {
  id uuid [pk, default: `gen_random_uuid()`]
  name varchar(100) [not null, note: 'Amazon.ae, Noon.com, Sharaf DG']
  domain varchar(100) [not null, unique, note: 'amazon.ae, noon.com']
  country_code char(2) [not null, default: 'AE']
  currency char(3) [not null, default: 'AED']
  is_active boolean [not null, default: true]
  created_at timestamptz [not null, default: `now()`]
}

Table canonical_products {
  id uuid [pk, default: `gen_random_uuid()`]
  master_sku varchar(64) [not null, unique, note: 'e.g. MERC-APL-IPH16PM-256']
  title varchar(500) [not null]
  brand varchar(100) [not null]
  model varchar(100)
  ean_or_upc varchar(32) [note: 'Global barcode identifier']
  mpn varchar(64) [note: 'Manufacturer Part Number']
  category_path varchar(255) [note: 'Electronics > Smartphones']
  normalized_specs jsonb [not null, default: '{}', note: 'Unified specs (Storage, RAM, Color)']
  created_at timestamptz [not null, default: `now()`]
  updated_at timestamptz [not null, default: `now()`]

  indexes {
    ean_or_upc [name: 'idx_canonical_ean']
    (brand, model) [name: 'idx_canonical_brand_model']
  }
}

Table store_listings {
  id uuid [pk, default: `gen_random_uuid()`]
  store_id uuid [not null, ref: > stores.id]
  canonical_product_id uuid [ref: > canonical_products.id, note: 'Nullable if unmatched']
  store_sku varchar(100) [not null, note: 'ASIN / Noon SKU']
  url text [not null]
  raw_title varchar(1000) [not null]
  raw_brand varchar(150)
  
  current_price_aed numeric(12, 2) [note: 'Latest active price in AED']
  original_price_aed numeric(12, 2)
  in_stock boolean [not null, default: true]
  seller_name varchar(255) [note: 'Merchant selling the item']
  is_prime_or_express boolean [default: false, note: 'Noon Express / Amazon Prime']
  
  match_status match_status_enum [not null, default: 'PENDING']
  match_confidence numeric(4, 3) [note: '0.000 to 1.000 score']
  match_algorithm match_algorithm_enum
  raw_attributes jsonb [not null, default: '{}', note: 'Raw crawled specs']
  last_crawled_at timestamptz [not null, default: `now()`]
  created_at timestamptz [not null, default: `now()`]

  indexes {
    (store_id, store_sku) [unique, name: 'uq_store_listing_sku']
    canonical_product_id [name: 'idx_listings_canonical']
    match_status [name: 'idx_listings_status']
  }
}

Table listing_price_periods {
  id bigint [pk, increment]
  store_listing_id uuid [not null, ref: > store_listings.id]
  price_aed numeric(12, 2) [not null, note: 'The active price level']
  original_price_aed numeric(12, 2) [note: 'List / Strike-through price']
  discount_percent numeric(5, 2) [note: 'Discount vs original price']
  in_stock boolean [not null, default: true]
  seller_name varchar(255)

  started_at timestamptz [not null, note: 'When this exact price level was first seen']
  last_confirmed_at timestamptz [not null, note: 'Sliding date: updated on every crawl while price remains unchanged']
  ended_at timestamptz [note: 'NULL while active. Set to timestamp of price change when replaced']
  
  previous_price_aed numeric(12, 2) [note: 'Previous price before this change occurred']
  price_change_percent numeric(5, 2) [note: 'Delta from previous price (e.g. -15.5% drop)']
  is_current boolean [not null, default: true, note: 'TRUE for active price, FALSE once price changes']

  indexes {
    (store_listing_id, is_current) [name: 'idx_price_period_current']
    (store_listing_id, started_at) [name: 'idx_price_period_timeline']
  }
}

Table organizations {
  id uuid [pk, default: `gen_random_uuid()`]
  name varchar(200) [not null]
  billing_email varchar(255) [not null]
  credit_balance integer [not null, default: 0, note: 'Available request credits']
  tier subscription_tier_enum [not null, default: 'STARTER_10K']
  created_at timestamptz [not null, default: `now()`]
}

Table users {
  id uuid [pk, default: `gen_random_uuid()`]
  organization_id uuid [not null, ref: > organizations.id]
  email varchar(255) [not null, unique]
  full_name varchar(150) [not null]
  role varchar(50) [not null, default: 'MEMBER']
  created_at timestamptz [not null, default: `now()`]
}

Table api_keys {
  id uuid [pk, default: `gen_random_uuid()`]
  organization_id uuid [not null, ref: > organizations.id]
  key_prefix varchar(12) [not null, note: 'e.g. merc_live_']
  hashed_secret varchar(128) [not null, note: 'Argon2 / SHA256 hashed']
  name varchar(100) [not null]
  is_active boolean [not null, default: true]
  last_used_at timestamptz
  expires_at timestamptz
  created_at timestamptz [not null, default: `now()`]

  indexes {
    hashed_secret [unique, name: 'uq_api_key_secret']
  }
}

Table credit_ledger {
  id uuid [pk, default: `gen_random_uuid()`]
  organization_id uuid [not null, ref: > organizations.id]
  amount integer [not null, note: '+10000 for pack purchase, -1 for API lookup']
  balance_after integer [not null]
  transaction_type credit_tx_type_enum [not null]
  idempotency_key varchar(128) [unique, note: 'Prevents double-charging']
  metadata jsonb
  created_at timestamptz [not null, default: `now()`]

  indexes {
    (organization_id, created_at) [name: 'idx_ledger_org_date']
  }
}

TableGroup Catalog_And_Matching {
  stores
  canonical_products
  store_listings
}

TableGroup Price_History {
  listing_price_periods
}

TableGroup Commercial_And_Billing {
  organizations
  users
  api_keys
  credit_ledger
}
```

---

## 4. Change-Point Price Tracking Lifecycle (SCD Type 2)

Unlike naive time-series tables that log an insert on every crawl (producing hundreds of millions of redundant identical rows), Mercora uses change-point intervals:

### Lifecycle Rules:
1. **First Crawl (Day 1)**:
   - Listing discovered at `4,699 AED`.
   - Creates a record in `listing_price_periods`:
     - `price_aed` = 4699.00
     - `started_at` = Day 1 (08:00 UTC)
     - `last_confirmed_at` = Day 1 (08:00 UTC)
     - `ended_at` = `NULL`
     - `is_current` = `true`
2. **Subsequent Crawls (Days 2 to 14 - Price Unchanged)**:
   - The crawler finds the listing still at `4,699 AED`.
   - **Zero rows inserted.**
   - `UPDATE listing_price_periods SET last_confirmed_at = NOW() WHERE id = @activeId;`
   - `UPDATE store_listings SET last_crawled_at = NOW() WHERE id = @listingId;`
3. **Price Drop Event (Day 15 - Price Drops to 4,299 AED)**:
   - Crawler detects new price `4,299 AED` (a drop of 400 AED / 8.5%).
   - Transaction executes:
     1. Close active record:
        ```sql
        UPDATE listing_price_periods 
        SET ended_at = NOW(), is_current = false 
        WHERE store_listing_id = @listingId AND is_current = true;
        ```
     2. Insert new price period:
        ```sql
        INSERT INTO listing_price_periods (
            store_listing_id, price_aed, original_price_aed, discount_percent, 
            started_at, last_confirmed_at, ended_at, previous_price_aed, price_change_percent, is_current
        ) VALUES (
            @listingId, 4299.00, 5099.00, 15.69,
            NOW(), NOW(), NULL, 4699.00, -8.51, true
        );
        ```
     3. Update real-time snapshot on `store_listings`:
        ```sql
        UPDATE store_listings 
        SET current_price_aed = 4299.00, original_price_aed = 5099.00, last_crawled_at = NOW() 
        WHERE id = @listingId;
        ```

### Why this design excels:
- **Exact Discount Duration**: Duration = `ended_at - started_at` (or `last_confirmed_at - started_at` while active).
- **Instant Volatility Analytics**: Count price changes with `COUNT(*) FROM listing_price_periods WHERE store_listing_id = @id`.
- **Precomputed Change %**: Find deep discounts immediately via `WHERE price_change_percent <= -15.0`.

---

## 5. Entity Resolution (Matching Engine Pipeline)

Matching a scraped listing to a canonical product follows a tiered resolution cascade:

```mermaid
flowchart TD
    Raw[Raw Listing Scraped] --> T1{Tier 1: Barcode / EAN / UPC?}
    T1 -- Found Exact Match --> MatchT1[Auto-Match: Confidence 1.00<br>Algorithm: EXACT_BARCODE]
    T1 -- Missing / Invalid --> T2{Tier 2: Brand + MPN / Model Exact?}
    T2 -- Found Exact Match --> MatchT2[Auto-Match: Confidence 0.98<br>Algorithm: SPEC_FINGERPRINT]
    T2 -- Missing / Divergent --> T3[Tier 3: Elasticsearch Candidate Query<br>Fuzzy BM25 + Field Boosting]
    T3 --> ScoreCalc[Calculate Composite Score:<br>Title Sim + Specs Compatibility]
    ScoreCalc --> ScoreCheck{Score >= Threshold?}
    ScoreCheck -- Score >= 0.85 --> AutoMatchT3[Auto-Match: Confidence Score<br>Algorithm: AI_EMBEDDING]
    ScoreCheck -- 0.70 <= Score < 0.85 --> Review[Flag for Manual Review<br>Status: MANUAL_REVIEW]
    ScoreCheck -- Score < 0.70 --> NewMaster[Generate New CanonicalProduct<br>Status: PENDING]
```

---

## 6. Commercial Model & Usage-Based Billing

### Pricing Tiers:
- **Starter Pack**: **$60 for 10,000 requests** ($0.006 / request).
- **Pro Pack**: **$300 for 100,000 requests** ($0.003 / request).
- **Validity**: 30-day recurring quota or prepaid credit packs with auto-recharge threshold.

### Atomic Credit Deduction:
All API calls pass through an authentication & credit check middleware before execution:
```sql
UPDATE organizations 
SET credit_balance = credit_balance - 1 
WHERE id = @orgId AND credit_balance >= 1 
RETURNING credit_balance;
```
If 0 rows are affected, the API immediately halts and returns `402 Payment Required`.
An immutable log is appended to `credit_ledger` with an idempotency key to prevent double deductions.
