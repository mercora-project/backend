# Mercora Project Memory & Master Blueprint

**Document Version:** 2.0 (Comprehensive Snapshot)  
**Last Updated:** 2026-10-04  
**Project Path:** `/home/kian/my-projects/Mercora`  
**Git Branch:** `develop`  
**Tech Stack:** .NET 10, C# 13, EF Core, PostgreSQL 17, Redis, Elasticsearch, Docker  

---

## 1. Executive Summary & Business Vision

Mercora is an enterprise B2B Data-as-a-Service (DaaS) and competitive intelligence platform focused on the **UAE e-commerce market** (Amazon.ae, Noon.com, Sharaf DG, Carrefour UAE, Lulu Hypermarket), with currency standardized in **AED**.

### The Core Problem Solved
Raw scraped data is practically worthless on its own. The commercial value lies in **Entity Resolution** (cross-store product matching) and **Precise Historical Price Tracking**:
- Identifying that an *iPhone 16 Pro Max 256GB* on Amazon.ae is the exact same product on Noon.com and Sharaf DG, despite completely different titles, store-specific SKUs, and mixed Arabic/English attributes.
- Tracking real-time price disparities, Buy Box changes, stock-outs, and historical price drops across all competing stores.

### Target Personas & Commercial Value in the UAE/GCC:
1. **Brand Manufacturers & Master Distributors** (e.g. Apple/Samsung distributors, Dyson, L'Oréal, Unilever, FMCG):
   - *Use case*: MAP (Minimum Advertised Price) monitoring, unauthorized grey-market import detection, 3P seller attribution on Amazon/Noon.
   - *Budget*: $2,000 – $6,000 / month ($24k – $72k ARR).
2. **E-Commerce Merchants & Power Sellers** (Top 3P sellers on Amazon.ae and Noon):
   - *Use case*: Real-time competitor price tracking and dynamic repricing.
   - *Budget*: $300 – $1,500 / month.
3. **Major Retail Chains & Market Researchers** (Sharaf DG, Carrefour, Virgin Megastore, Hedge Funds):
   - *Use case*: Category digital shelf index, inflation analytics, multi-store price disparity feeds.

### The UAE & Saudi Arabia (GCC) Moat:
- Western tools (Keepa, Helium10, Profitero) struggle in the Middle East due to weak Noon.com coverage, bilingual Arabic/English catalog differences, and hyper-fragmented 3P marketplace sellers.
- UAE products overlap by **> 70%** with Saudi Arabia (KSA). Building the UAE engine creates an immediate bridge into Saudi Arabia (a $25B+ market, 3x larger than UAE) with near-zero code rework.

---

## 2. Commercial Pricing & Billing Model

### The Prepaid Quota Architecture:
- Standard Production Packs:
  - **Starter Pack**: 10,000 product requests ($0.006 / request).
  - **Pro Pack**: 100,000 product requests ($0.003 / request).
  - **Enterprise Pack**: 1,000,000 product requests ($0.001 / request).
- **Promotional Free Setting Active**:
  - All credit packages (`starter_10k`, `pro_100k`, `enterprise_1m`) are currently configured to **0.00 AED** ($0.00) via [`BillingPlans.cs`](file:///home/kian/my-projects/Mercora/src/Mercora.Application/Billing/BillingPlans.cs).
  - Allows full platform adoption and testing free of charge while keeping the double-entry accounting ledger and atomic quota deduction middleware fully operational.
  - Organizations claim credit allocations via `POST /api/v1/credits/packages/claim`.

### Atomic Balance Enforcement:
- API key authentication with atomic credit deduction in PostgreSQL prevents race conditions and over-consumption:
  ```sql
  UPDATE organizations
  SET credit_balance = credit_balance - 1
  WHERE id = @id AND credit_balance >= 1
  RETURNING credit_balance;
  ```
- Middleware [`QuotaDeductionFilter`](file:///home/kian/my-projects/Mercora/src/Mercora.Api/Filters/QuotaDeductionFilter.cs) returns HTTP 402 Payment Required on exhausted balance and injects `X-Credits-Remaining` header on success.

---

## 3. Polyglot Storage Architecture

| Technology | Role | Why It Was Chosen |
| :--- | :--- | :--- |
| **PostgreSQL 17** | **Single Source of Truth** | Relational catalog graph, ACID customer credit ledger, JSONB specs with GIN indexes, and compact binary row storage for SCD Type 2 price history. |
| **Elasticsearch** | **Matching & Search Engine** | BM25 fuzzy scoring, token n-grams, and field-boosted candidate generation during entity resolution. (NOT used as primary DB to avoid Lucene write overhead). |
| **Redis** | **High-Speed Cache Shield** | Caches pre-resolved matched JSON responses to serve external customer API calls in **< 1ms** without touching PostgreSQL. Also handles API rate limiting. |

---

## 4. Entity Resolution (3-Tier Matching Cascade)

A scraped listing is resolved against canonical master products through a 3-tier cascade:

```mermaid
flowchart TD
    Raw[Scraped Listing from Store] --> T1{Tier 1: Global Barcode?}
    T1 -- Exact EAN / UPC / GTIN Match --> M1[Auto-Match: Confidence 1.00<br>Algorithm: EXACT_BARCODE]
    T1 -- Missing / Incomplete --> T2{Tier 2: Brand + Model / MPN Exact?}
    T2 -- Normalized Specs Match --> M2[Auto-Match: Confidence 0.98<br>Algorithm: SPEC_FINGERPRINT]
    T2 -- Divergent / Fuzzy --> T3[Tier 3: Elasticsearch Candidate Query<br>Fuzzy BM25 + Field Weight Boosting]
    T3 --> ScoreCalc[Compute Composite Compatibility Score]
    ScoreCalc --> Threshold{Score Evaluation}
    Threshold -- Score >= 0.85 --> M3[Auto-Match: Confidence Score<br>Algorithm: AI_EMBEDDING]
    Threshold -- 0.70 <= Score < 0.85 --> Review[Flag for Review<br>Status: MANUAL_REVIEW]
    Threshold -- Score < 0.70 --> NewMaster[Create New CanonicalProduct<br>Status: PENDING]
```

Implemented in [`ResolveListingMatchHandler.cs`](file:///home/kian/my-projects/Mercora/src/Mercora.Application/Catalog/ResolveListingMatch/ResolveListingMatchHandler.cs).

---

## 5. Precise Change-Point Price Tracking (SCD Type 2)

### Why Naive Daily Snapshots Fail:
100,000 products scraped daily create **36.5 million redundant rows per year**, 95% of which contain identical prices.

### The Change-Point Solution (`listing_price_periods`):
In e-commerce, only **2% to 5%** of products change price on any given day. Mercora uses **Slowly Changing Dimensions (SCD Type 2)** interval tracking:
- `started_at`: When this exact price level began.
- `last_confirmed_at`: Sliding timestamp updated on every unchanged crawl via [`ConfirmPrice()`](file:///home/kian/my-projects/Mercora/src/Mercora.Domain/Entities/ListingPricePeriod.cs#L103-L112). **Zero new rows created.**
- `ended_at` & `is_current`: Closed via [`Close()`](file:///home/kian/my-projects/Mercora/src/Mercora.Domain/Entities/ListingPricePeriod.cs#L114-L124) only when the price actually changes.
- Precomputed metrics: `previous_price_aed`, `price_change_percent`, `discount_percent`.

### Storage Math:
- 100,000 listings $\times$ 3% daily change rate = **~3,000 rows/day** = **~1.1M rows/year**.
- At ~100 bytes per binary row, 1 full year of price history takes only **~110 Megabytes** in PostgreSQL (compared to 4–8 GB in MongoDB/Elasticsearch).

---

## 6. Database Schema & Relational Tables

Full visual schema is viewable by pasting the DBML from [`docs/database-design.md`](file:///home/kian/my-projects/Mercora/docs/database-design.md) into [dbdiagram.io](https://dbdiagram.io/d).

### Core Tables:
1. `stores`: Retailer definition (`name`, `domain`, `country_code = 'AE'`, `currency = 'AED'`, `is_active`).
2. `canonical_products`: Master SKU (`master_sku`, `title`, `brand`, `model`, `ean_or_upc`, `mpn`, `normalized_specs jsonb` with GIN index).
3. `store_listings`: Individual store listing (`store_id`, `canonical_product_id`, `store_sku`, `url`, `current_price_aed`, `match_status`, `match_confidence`, `match_algorithm`). Unique on `(store_id, store_sku)`.
4. `listing_price_periods`: Change-point price intervals (`price_aed`, `original_price_aed`, `discount_percent`, `started_at`, `last_confirmed_at`, `ended_at`, `previous_price_aed`, `price_change_percent`, `is_current`). Composite indexes on `(store_listing_id, is_current)` and `(store_listing_id, started_at)`.
5. `organizations`: Customer accounts (`name`, `billing_email`, `credit_balance`, `tier`).
6. `users`: Account members (`email`, `full_name`, `role`, `hashed_password`).
7. `api_keys`: Customer authentication (`organization_id`, `key_prefix`, `hashed_secret`, `is_active`, `expires_at`, `last_used_at`).
8. `credit_ledger`: Immutable double-entry balance log (`organization_id`, `amount`, `balance_after`, `transaction_type`, `idempotency_key`, `metadata_json`). Unique on `idempotency_key`.

---

## 7. Current Implementation Status (Green State)

### Phase 1 Completed:
- Authentication & Identity: JWT, Refresh Tokens, Password Reset with Smtp/Resend email service.
- Clean Architecture project layout enforced (.NET 10, C# 13).

### Phase 2 Completed:
1. **Generic Entity Base & Domain Entities**:
   - Generic `Entity<TId>` supporting `Guid` and `long` keys.
   - Domain enums: `MatchStatus`, `MatchAlgorithm`, `SubscriptionTier`, `CreditTransactionType`.
   - Rich Domain Entities: `Store`, `CanonicalProduct`, `StoreListing`, `ListingPricePeriod`, `Organization`, `ApiKey`, `CreditLedgerEntry`.
2. **EF Core Persistence**:
   - Configurations in `Mercora.Infrastructure/Persistence/Configurations/` with collations, GIN index on `normalized_specs`, composite indexes.
   - Migration `20261004125308_AddCatalogAndPricingEngine` applied cleanly.
   - Idempotent `update.sql` generated at repository root.
3. **API Key Authentication & Quota System**:
   - `IApiKeyValidator` & `ApiKeyValidator` with SHA-256 hashed secret validation.
   - `IQuotaService` & `QuotaService` with atomic PostgreSQL credit deductions, top-ups (`AddCreditsAsync`), and immutable double-entry ledger logging.
   - `ApiKeyAuthenticationHandler` for `X-Api-Key` headers.
   - `QuotaDeductionFilter` returning HTTP 402 on exhausted balance with `X-Credits-Remaining`.
   - Free promotional pricing (0.00 AED) across all tiers via `BillingPlans.cs` and `POST /api/v1/credits/packages/claim`.
4. **Application Layer Core Use Cases & APIs**:
   - Ingestion: `IngestStoreListingCommand` + `IngestStoreListingHandler` (coordinates SCD Type 2 sliding confirmation vs period closure).
   - 3-Tier Resolution Engine: `ResolveListingMatchCommand` + `ResolveListingMatchHandler` (Tier 1 Barcode $\to$ Tier 2 Specs $\to$ Tier 3 Candidate Query).
   - Read Aggregation: `GetCanonicalProductByIdQuery` + `GetCanonicalProductByIdHandler` (caching, price aggregations, and listing comparisons).
   - Multi-Attribute Search: `SearchProductsQuery` + `SearchProductsHandler`.
   - Minimal API Endpoints in `CatalogEndpoints.cs`:
     - `GET /api/v1/products/{id:guid}` (Protected by `ApiKey` and `QuotaDeductionFilter`)
     - `GET /api/v1/products/search` (Protected by `ApiKey` and `QuotaDeductionFilter`)
     - `POST /api/v1/listings/ingest`
     - `POST /api/v1/listings/ingest-batch` (High-throughput batch queueing)
     - `POST /api/v1/listings/{id:guid}/resolve`
     - `GET /api/v1/listings/{id:guid}`
5. **High-Throughput Worker Pipeline & Search Engine**:
   - `PostgresBulkListingIngestionService`: High-throughput PostgreSQL binary `COPY` via `NpgsqlBinaryImporter` with set-based SCD Type 2 staging upserts (bypassing EF Core change tracker for bulk ingestion loops).
   - `RedisListingIngestionQueue`: Redis list queueing with in-memory channel fallback.
   - `ListingIngestionWorker` (`src/Mercora.Worker/`): Continuous background ingestion service dequeuing batches, streaming via binary `COPY`, and processing unmatched listings.
   - `ElasticsearchProductSearchService`: Elasticsearch 9.x integration (`Elastic.Clients.Elasticsearch`) with BM25 fuzzy scoring, field boosting (Title^3, Brand^2, Model^2.5, MPN^2), `IProductIndexService`, and database tokenizer fallback.
6. **Multi-Currency & Dual-Price Engine (GCC & Middle East Expansion)**:
   - `ExchangeRateHelper` domain utility mapping GCC pegs (AED 3.6725, SAR 3.75, QAR 3.64, KWD 0.307, BHD 0.376, OMR 0.3845) and broader MENA (EGP) with USD normalization.
   - Dual-Price Storage on `store_listings` and `listing_price_periods`:
     - Local currency: `currency` (VARCHAR 3, default 'AED'), `current_price` (DECIMAL 12,2), `original_price` (DECIMAL 12,2).
     - Standardized USD benchmarks: `current_price_usd`, `original_price_usd`, `previous_price_usd`, `fx_rate_used`.
   - Inflation & Forex Isolation: SCD Type 2 price changes evaluated strictly on native store price and currency (forex rate fluctuations never trigger false price period changes).
   - PostgreSQL binary `COPY` ingestion pipeline updated for high-throughput multi-currency records.
   - EF Core Migration `20261008110530_AddMultiCurrencyPriceTracking` applied to PostgreSQL.
7. **Test Suite**:
   - **151 passing tests, 0 warnings, 0 errors** across Domain (68), Application (61), Architecture (1), and Integration (21) test projects.

---

## 8. Phase 2 Implementation Roadmap (Remaining Steps)

1. **Historical Price Analytics Endpoint**:
   - `GET /api/v1/products/{id}/price-history` exposing SCD Type 2 price intervals for frontend charting.
2. **Distributed Redis Cache Shield & Scraper Feeds**:
   - Production Redis cache shield and Scrapy spider stream feeds.

---

## 9. Non-Negotiable Engineering Rules

1. **NEVER run `git commit` or `git push`**: All commits and pushes are performed manually by the repository owner (Kian).
2. **Minimal Comments & No XML Docs**:
   - Write C# code clean and bare.
   - No inline explanatory comments and no XML doc comments (`/// <summary>`, `<remarks>`, `<see cref>`).
   - Names and architecture must carry the meaning. Rationale, trade-offs, and design notes belong in the chat conversation, not inside code files.
3. **Clean Architecture Boundaries**:
   - `Domain` depends on nothing.
   - `Application` depends only on `Domain`.
   - `Infrastructure` implements `Application` abstractions.
   - `Api` and `Worker` are host entry points.
4. **External Identifiers are Strings**: Store SKUs and external IDs must be `string` with `COLLATE "C"` to preserve leading zeros.
5. **All Timestamps are UTC**: Enforce `now.Offset == TimeSpan.Zero` via `RequireUtc()`.
6. **No `SaveChanges` in Ingestion Loops**: Bulk ingestion paths must bypass EF Core and use Npgsql binary `COPY` or set-based staging upserts.
