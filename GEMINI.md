# Mercora — Agent Instructions & Project Memory

## 1. Non-Negotiable Engineering Rules
- **NEVER run `git commit` or `git push`**: All commits and pushes are performed manually by the repository owner (Kian).
- **Minimal Comments & No XML Docs**:
  - Write C# code clean and bare.
  - No inline explanatory comments and no XML doc comments (`/// <summary>`, `<remarks>`, `<see cref>`).
  - Names and architecture must carry the meaning. Rationale, trade-offs, and design notes belong in the chat conversation, not inside code files.
- **Clean Architecture Boundaries**:
  - `Domain` depends on nothing.
  - `Application` depends only on `Domain`.
  - `Infrastructure` implements `Application` abstractions.
  - `Api` and `Worker` are host entry points.
- **External Identifiers are Strings**: Store SKUs and external IDs must be `string` with `COLLATE "C"` to preserve leading zeros.
- **All Timestamps are UTC**: Enforce `now.Offset == TimeSpan.Zero` via `RequireUtc()`.
- **No `SaveChanges` in Ingestion Loops**: Bulk ingestion paths must bypass EF Core and use Npgsql binary `COPY` or set-based staging upserts.

---

## 2. Business Domain & Architecture Blueprint
Mercora is an enterprise B2B Data-as-a-Service (DaaS) and competitive intelligence platform focused on the **UAE e-commerce market** (Amazon.ae, Noon.com, Sharaf DG, Carrefour UAE, Lulu Hypermarket), standardized in **AED**.

### Core Storage Roles:
- **PostgreSQL 17**: Single source of truth (relational catalog graph, ACID customer credit ledger, JSONB specs with GIN indexes, compact binary row storage for SCD Type 2 price history).
- **Elasticsearch**: Matching & candidate search engine (BM25 fuzzy scoring, token n-grams, field-boosted candidate generation).
- **Redis**: High-speed cache shield (< 1ms API responses) and rate limiting.

### 3-Tier Entity Resolution Cascade:
1. **Tier 1 (Global Barcode)**: Exact EAN / UPC / GTIN match $\to$ Confidence 1.00 (`EXACT_BARCODE`).
2. **Tier 2 (Normalized Specs)**: Brand + Model / MPN exact fingerprint $\to$ Confidence 0.98 (`SPEC_FINGERPRINT`).
3. **Tier 3 (Elasticsearch Candidate Query)**: Fuzzy BM25 + field boosting:
   - Score $\ge 0.85$: Auto-match (`AI_EMBEDDING`)
   - $0.70 \le \text{Score} < 0.85$: Flag for `MANUAL_REVIEW`
   - Score $< 0.70$: Create new `CanonicalProduct` (`PENDING`)

### Change-Point Price Tracking (SCD Type 2):
- Managed via `listing_price_periods` table.
- Unchanged price crawls call `ConfirmPrice()` to update sliding `last_confirmed_at` (zero new rows created).
- Price changes call `Close()` (`is_current = false`, `ended_at = utcNow`) and open a new period.

---

## 3. Current Implementation Status
- **Phase 1 Complete**: JWT auth, refresh tokens, password reset with Resend email, Clean Architecture setup.
- **Phase 2 Domain Complete**:
  - Generic `Entity<TId>` base class with backward-compatible `long` support.
  - Enums: `MatchStatus`, `MatchAlgorithm`, `SubscriptionTier`, `CreditTransactionType`.
  - Rich Domain Entities: `Store`, `CanonicalProduct`, `StoreListing`, `ListingPricePeriod`, `Organization`, `ApiKey`, `CreditLedgerEntry`.
- **Phase 2 EF Core Persistence Complete**:
  - Entity configurations for all 7 entities with indexes, collations, and GIN index on `normalized_specs`.
  - EF Core Migration `AddCatalogAndPricingEngine` generated cleanly.
- **Phase 2 API Key Authentication & Quota Middleware Complete**:
  - `IApiKeyValidator` & `ApiKeyValidator` with SHA256 hashed secret validation and usage tracking.
  - `IQuotaService` & `QuotaService` with atomic PostgreSQL credit deductions, top-ups (`AddCreditsAsync`), and immutable double-entry ledger logging.
  - `ApiKeyAuthenticationHandler` for `X-Api-Key` headers.
  - `QuotaDeductionFilter` endpoint filter returning HTTP 402 on exhausted credits with `X-Credits-Remaining` header.
  - Free Promotional Pricing: All credit packages (`starter_10k`, `pro_100k`, `enterprise_1m`) set to **0.00 AED** ($0.00) via `BillingPlans.cs`.
  - Claim Endpoint: `POST /api/v1/credits/packages/claim` allows organizations to claim credit allocations free of charge while keeping the quota counter active.
- **Phase 2 Application Layer Core Use Cases & Catalog APIs Complete**:
  - Abstractions: `IStoreListingRepository`, `ICanonicalProductRepository`, `IProductSearchService`, `ICacheService`.
  - Ingestion Use Case: `IngestStoreListingCommand` + `IngestStoreListingHandler` (coordinates SCD Type 2 sliding window price confirmation via `ConfirmPrice()` vs period closure via `Close()` and opening a new period).
  - 3-Tier Resolution Engine: `ResolveListingMatchCommand` + `ResolveListingMatchHandler` (Tier 1 Barcode 1.00 $\to$ Tier 2 Specs 0.98 $\to$ Tier 3 Candidate Query: $\ge 0.85$ AutoMatch, $0.70 - 0.85$ FlagForReview, $< 0.70$ New Canonical).
  - Read Use Case: `GetCanonicalProductByIdQuery` + `GetCanonicalProductByIdHandler` (caching, price aggregations: lowest/highest price, and cross-store listing comparison).
  - Catalog Endpoints (`src/Mercora.Api/Endpoints/CatalogEndpoints.cs`):
    - `GET /api/v1/products/{id:guid}` (protected by `ApiKey` authentication and `QuotaDeductionFilter`)
    - `GET /api/v1/products/search` (multi-attribute fuzzy search with quota deduction)
    - `POST /api/v1/listings/ingest`
    - `POST /api/v1/listings/ingest-batch` (high-throughput batch queueing)
    - `POST /api/v1/listings/{id:guid}/resolve`
    - `GET /api/v1/listings/{id:guid}`
- **Phase 2 High-Throughput Worker Pipeline & Search Engine Complete**:
  - `PostgresBulkListingIngestionService`: High-throughput PostgreSQL binary `COPY` via `NpgsqlBinaryImporter` with set-based SCD Type 2 staging upserts (bypassing EF Core change tracker for bulk ingestion loops).
  - `RedisListingIngestionQueue`: Redis list queueing with in-memory channel fallback.
  - `ListingIngestionWorker` (`src/Mercora.Worker/`): Continuous background ingestion service dequeuing batches, streaming via binary `COPY`, and processing unmatched listings.
  - `ElasticsearchProductSearchService`: Elasticsearch 9.x integration (`Elastic.Clients.Elasticsearch`) with BM25 fuzzy scoring, field boosting (Title^3, Brand^2, Model^2.5, MPN^2), `IProductIndexService`, and database tokenizer fallback.
- **Phase 2 Multi-Currency & Dual-Price Engine (GCC & Middle East Expansion) Complete**:
  - `ExchangeRateHelper`: Centralized domain peg utility for GCC (AED 3.6725, SAR 3.75, QAR 3.64, KWD 0.307, BHD 0.376, OMR 0.3845) and broader MENA (EGP) with USD normalization.
  - Dual-Price Storage on `store_listings` and `listing_price_periods`:
    - Native `currency` (VARCHAR 3, default 'AED'), `current_price` (DECIMAL 12,2), `original_price` (DECIMAL 12,2).
    - Standardized USD benchmarks: `current_price_usd`, `original_price_usd`, `previous_price_usd`, `fx_rate_used`.
  - Inflation / Forex Isolation: SCD Type 2 price changes evaluated strictly on native store price and currency (forex fluctuations never trigger false price period changes).
  - EF Core Migration `AddMultiCurrencyPriceTracking` generated and applied to PostgreSQL.
  - Updated PostgreSQL binary `COPY` ingestion pipeline supporting all GCC/MENA currencies.
  - Test suite: **151 passing tests, 0 warnings, 0 errors** across Domain, Application, Integration, and Architecture test projects.

---

## 4. Phase 2 Implementation Roadmap (Next Steps)
1. **Historical Price Analytics Endpoint**:
   - `GET /api/v1/products/{id}/price-history`: SCD Type 2 price interval charting for frontend visualization with dual-currency view (local currency vs USD constant-currency).
2. **Deterministic Attribute Extractor & Anti-Collision Gate**:
   - Extract storage (128GB, 256GB, 1TB), RAM, pack count, and volume to veto false merges in entity resolution.
3. **Human-in-the-Loop (HITL) Review & Merge/Split APIs**:
   - Operations queue for `ManualReview` listings (`GET /api/v1/listings/unmatched`, `POST /api/v1/products/{id}/merge-listing`).


---

## 5. Memory & Knowledge Base Directory Locations
- **Workspace Memory & Architecture Docs**:
  - `/home/kian/my-projects/Mercora/PROJECT_MEMORY.md`: Comprehensive snapshot of business model, entity resolution, storage design, and SCD Type 2 tracking.
  - `/home/kian/my-projects/Mercora/docs/MERCORA_PROJECT_MEMORY.md`: Documented project memory snapshot.
  - `/home/kian/my-projects/Mercora/docs/database-design.md`: Full DBML schema design, PostgreSQL relational layouts, and index definitions.
- **User Coding Preferences & Claude CLI Memory**:
  - `/home/kian/.claude/projects/-home-kian-my-projects-Mercora/memory/`: User preferences store (`MEMORY.md`, `minimal-comments-no-xml-docs.md`).
  - `/home/kian/.claude/projects/-home-kian-my-projects-Mercora/`: Claude session history and transcripts.
- **Antigravity CLI Sessions & Brain Logs**:
  - `/home/kian/.gemini/antigravity-cli/brain/a0c88185-6a43-40d8-8f47-a7c290e16180/`: Active Mercora development session transcripts.
  - `/home/kian/.gemini/antigravity-cli/brain/bd6debc9-51b4-491d-ab97-38707c7932ed/`: Multi-project session routing and history.
  - `/home/kian/.gemini/antigravity-cli/brain/4b8fabb6-bddf-4d2f-8b29-8cdc5b610409/`: Current active session artifact and task directory.

