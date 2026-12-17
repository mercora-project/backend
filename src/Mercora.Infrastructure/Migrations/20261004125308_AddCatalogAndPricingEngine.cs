using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Mercora.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogAndPricingEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "canonical_products",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    master_sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "C"),
                    title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    brand = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ean_or_upc = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true, collation: "C"),
                    mpn = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    category_path = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    normalized_specs = table.Column<string>(type: "jsonb", nullable: false, defaultValue: "{}"),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_canonical_products", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "organizations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    billing_email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    credit_balance = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    tier = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "Starter10K"),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_organizations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stores",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    domain = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    country_code = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false, defaultValue: "AE"),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false, defaultValue: "AED"),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stores", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "api_keys",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key_prefix = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    hashed_secret = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_api_keys", x => x.id);
                    table.ForeignKey(
                        name: "FK_api_keys_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "credit_ledger",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<int>(type: "integer", nullable: false),
                    balance_after = table.Column<int>(type: "integer", nullable: false),
                    transaction_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    metadata = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_credit_ledger", x => x.id);
                    table.ForeignKey(
                        name: "FK_credit_ledger_organizations_organization_id",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "store_listings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    store_id = table.Column<Guid>(type: "uuid", nullable: false),
                    canonical_product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    store_sku = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, collation: "C"),
                    url = table.Column<string>(type: "text", nullable: false),
                    raw_title = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    raw_brand = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    current_price_aed = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    original_price_aed = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    in_stock = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    seller_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    is_prime_or_express = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    match_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "Pending"),
                    match_confidence = table.Column<decimal>(type: "numeric(4,3)", precision: 4, scale: 3, nullable: true),
                    match_algorithm = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    raw_attributes = table.Column<string>(type: "jsonb", nullable: false, defaultValue: "{}"),
                    last_crawled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_store_listings", x => x.id);
                    table.ForeignKey(
                        name: "FK_store_listings_canonical_products_canonical_product_id",
                        column: x => x.canonical_product_id,
                        principalTable: "canonical_products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_store_listings_stores_store_id",
                        column: x => x.store_id,
                        principalTable: "stores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "listing_price_periods",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    store_listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price_aed = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    original_price_aed = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    in_stock = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    seller_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    previous_price_aed = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    price_change_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    is_current = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listing_price_periods", x => x.id);
                    table.ForeignKey(
                        name: "FK_listing_price_periods_store_listings_store_listing_id",
                        column: x => x.store_listing_id,
                        principalTable: "store_listings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_api_keys_organization_id",
                table: "api_keys",
                column: "organization_id");

            migrationBuilder.CreateIndex(
                name: "uq_api_key_secret",
                table: "api_keys",
                column: "hashed_secret",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_canonical_brand_model",
                table: "canonical_products",
                columns: new[] { "brand", "model" });

            migrationBuilder.CreateIndex(
                name: "idx_canonical_ean",
                table: "canonical_products",
                column: "ean_or_upc");

            migrationBuilder.CreateIndex(
                name: "idx_canonical_normalized_specs",
                table: "canonical_products",
                column: "normalized_specs")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_canonical_products_master_sku",
                table: "canonical_products",
                column: "master_sku",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_ledger_org_date",
                table: "credit_ledger",
                columns: new[] { "organization_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "uq_credit_ledger_idempotency",
                table: "credit_ledger",
                column: "idempotency_key",
                unique: true,
                filter: "idempotency_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "idx_price_period_current",
                table: "listing_price_periods",
                columns: new[] { "store_listing_id", "is_current" });

            migrationBuilder.CreateIndex(
                name: "idx_price_period_timeline",
                table: "listing_price_periods",
                columns: new[] { "store_listing_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_organizations_billing_email",
                table: "organizations",
                column: "billing_email");

            migrationBuilder.CreateIndex(
                name: "idx_listings_canonical",
                table: "store_listings",
                column: "canonical_product_id");

            migrationBuilder.CreateIndex(
                name: "idx_listings_status",
                table: "store_listings",
                column: "match_status");

            migrationBuilder.CreateIndex(
                name: "uq_store_listing_sku",
                table: "store_listings",
                columns: new[] { "store_id", "store_sku" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stores_domain",
                table: "stores",
                column: "domain",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "api_keys");

            migrationBuilder.DropTable(
                name: "credit_ledger");

            migrationBuilder.DropTable(
                name: "listing_price_periods");

            migrationBuilder.DropTable(
                name: "organizations");

            migrationBuilder.DropTable(
                name: "store_listings");

            migrationBuilder.DropTable(
                name: "canonical_products");

            migrationBuilder.DropTable(
                name: "stores");
        }
    }
}
