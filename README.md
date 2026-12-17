# Mercora

Product data service: ingests product data from many source sites, serves it over an HTTP API,
and exports it in bulk as CSV.

## Architecture

Clean Architecture with the dependency rule enforced by tests in `tests/Mercora.Architecture.Tests`.

```
Mercora.Domain          -> (nothing)
Mercora.Application     -> Domain
Mercora.Infrastructure  -> Application
Mercora.Api             -> Application, Infrastructure   (HTTP host)
Mercora.Worker          -> Application, Infrastructure   (background host)
```

`Mercora.Api` and `Mercora.Worker` are the only projects that know Infrastructure exists, and only
to call `AddInfrastructure()`. Everything else depends on interfaces declared in
`Application/Abstractions`.

### Data flow

```
Scrapy / feeds -> Redis ---> Worker.IngestionService
                                 |-- IRawStore.Append(raw)            -> raw_products
                                 |-- IProductNormalizer -> Product
                                 |-- IProductStore.Upsert(product)    -> products   \  one
                                 '-- IOutbox.Enqueue(ProductChanged)  -> outbox     /  transaction
                                                |
                             Worker.IndexerService
                                 '-- IProductIndexer.BulkIndex(...)   -> Elasticsearch

Api  search / filter / facet  -> IProductSearch   -> Elasticsearch
     get by id / detail       -> IProductStore    -> PostgreSQL
     CSV export               -> IBulkExporter    -> PostgreSQL COPY -> response stream
```

PostgreSQL is the single source of truth. Elasticsearch is a disposable index rebuilt from
Postgres, fed by the outbox — so the index can lag but can never diverge permanently.

For the complete schema, entity resolution pipeline, and change-point price tracking specification, see [Database Design & Architecture](docs/database-design.md) and the comprehensive [Project Memory & Master Blueprint](docs/MERCORA_PROJECT_MEMORY.md).


## Running locally

```bash
docker compose up -d                       # postgres, elasticsearch, redis, minio
dotnet build
dotnet run --project src/Mercora.Api        # http://localhost:5xxx/scalar
dotnet run --project src/Mercora.Worker
```

Migrations:

```bash
dotnet ef migrations add <Name> -p src/Mercora.Infrastructure -s src/Mercora.Api
dotnet ef database update      -p src/Mercora.Infrastructure -s src/Mercora.Api
```

Tests:

```bash
dotnet test                                                  # unit + architecture
dotnet test tests/Mercora.Integration.Tests                  # requires Docker
```

## Conventions

- **One folder per use case** in `Application` — command/query, handler, validator and response
  live together, not split across `Commands/`/`Handlers/`/`Validators/`.
- **External identifiers are always `text`**, never integers, with `COLLATE "C"` on the column.
  Site SKUs can be numeric on one site and alphanumeric on another, and leading zeros must survive.
  Coerce to string in the normalizer.
- **Bulk paths bypass EF Core.** `COPY` via raw Npgsql for import and CSV export; EF Core is for
  CRUD and queries only.
- **Never `SaveChanges` in a loop.** Bulk-load to a staging table, then one set-based upsert.
- **Keyset pagination only.** `OFFSET` on the products table does not scale.
- Dynamic sort/filter fields must be allowlisted — column names cannot be parameterized.

## Package versions

Central Package Management: all versions live in `Directory.Packages.props`. Reference packages
from a `.csproj` without a `Version` attribute.
