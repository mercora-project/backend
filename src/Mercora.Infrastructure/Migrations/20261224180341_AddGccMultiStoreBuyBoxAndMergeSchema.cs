using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercora.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGccMultiStoreBuyBoxAndMergeSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_stores_domain",
                table: "stores");

            migrationBuilder.AddColumn<string>(
                name: "crawler_key",
                table: "stores",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "discovery_interval_hours",
                table: "stores",
                type: "integer",
                nullable: false,
                defaultValue: 168);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_discovery_triggered_at",
                table: "stores",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_refresh_dispatched_at",
                table: "stores",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "refresh_interval_minutes",
                table: "stores",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AlterColumn<decimal>(
                name: "original_price_usd",
                table: "store_listings",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldPrecision: 12,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "original_price",
                table: "store_listings",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldPrecision: 12,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "current_price_usd",
                table: "store_listings",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldPrecision: 12,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "current_price",
                table: "store_listings",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldPrecision: 12,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "price_usd",
                table: "listing_price_periods",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldPrecision: 12,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "price_change_percent",
                table: "listing_price_periods",
                type: "numeric(8,2)",
                precision: 8,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(5,2)",
                oldPrecision: 5,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "price",
                table: "listing_price_periods",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldPrecision: 12,
                oldScale: 2);

            migrationBuilder.AlterColumn<decimal>(
                name: "previous_price_usd",
                table: "listing_price_periods",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldPrecision: 12,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "previous_price",
                table: "listing_price_periods",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldPrecision: 12,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "original_price_usd",
                table: "listing_price_periods",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldPrecision: 12,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "original_price",
                table: "listing_price_periods",
                type: "numeric(14,3)",
                precision: 14,
                scale: 3,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldPrecision: 12,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_first_party",
                table: "listing_price_periods",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_prime_or_express",
                table: "listing_price_periods",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "previous_seller_name",
                table: "listing_price_periods",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "price_changed",
                table: "listing_price_periods",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "seller_changed",
                table: "listing_price_periods",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "stock_changed",
                table: "listing_price_periods",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<string>(
                name: "brand",
                table: "canonical_products",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);

            migrationBuilder.AddColumn<Guid>(
                name: "merged_into_id",
                table: "canonical_products",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "canonical_products",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.CreateTable(
                name: "canonical_product_identifiers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    canonical_product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    identifier_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    value = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, collation: "C"),
                    normalized_value = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, collation: "C"),
                    normalized_brand = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_canonical_product_identifiers", x => x.id);
                    table.ForeignKey(
                        name: "FK_canonical_product_identifiers_canonical_products_canonical_~",
                        column: x => x.canonical_product_id,
                        principalTable: "canonical_products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "canonical_product_merges",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_canonical_product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_canonical_product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    moved_listing_ids = table.Column<string>(type: "jsonb", nullable: false, defaultValue: "[]"),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    merged_by = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    merged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_canonical_product_merges", x => x.id);
                    table.ForeignKey(
                        name: "FK_canonical_product_merges_canonical_products_source_canonica~",
                        column: x => x.source_canonical_product_id,
                        principalTable: "canonical_products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_canonical_product_merges_canonical_products_target_canonica~",
                        column: x => x.target_canonical_product_id,
                        principalTable: "canonical_products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "listing_match_exclusions",
                columns: table => new
                {
                    store_listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    canonical_product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listing_match_exclusions", x => new { x.store_listing_id, x.canonical_product_id });
                    table.ForeignKey(
                        name: "FK_listing_match_exclusions_canonical_products_canonical_produ~",
                        column: x => x.canonical_product_id,
                        principalTable: "canonical_products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_listing_match_exclusions_store_listings_store_listing_id",
                        column: x => x.store_listing_id,
                        principalTable: "store_listings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_stores_crawler_key",
                table: "stores",
                column: "crawler_key");

            migrationBuilder.CreateIndex(
                name: "uq_stores_domain_country",
                table: "stores",
                columns: new[] { "domain", "country_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_listings_store_last_crawled",
                table: "store_listings",
                columns: new[] { "store_id", "last_crawled_at" });

            migrationBuilder.CreateIndex(
                name: "uq_price_period_one_current",
                table: "listing_price_periods",
                column: "store_listing_id",
                unique: true,
                filter: "is_current = true");

            migrationBuilder.AddCheckConstraint(
                name: "ck_price_period_price_or_oos",
                table: "listing_price_periods",
                sql: "price IS NOT NULL OR in_stock = false");

            migrationBuilder.CreateIndex(
                name: "idx_canonical_merged_into",
                table: "canonical_products",
                column: "merged_into_id");

            migrationBuilder.CreateIndex(
                name: "idx_canonical_status",
                table: "canonical_products",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "idx_canonical_identifier_lookup",
                table: "canonical_product_identifiers",
                columns: new[] { "identifier_type", "normalized_brand", "normalized_value" });

            migrationBuilder.CreateIndex(
                name: "idx_canonical_identifier_product",
                table: "canonical_product_identifiers",
                column: "canonical_product_id");

            migrationBuilder.CreateIndex(
                name: "uq_canonical_identifier_gtin",
                table: "canonical_product_identifiers",
                columns: new[] { "identifier_type", "normalized_value" },
                unique: true,
                filter: "identifier_type = 'Gtin'");

            migrationBuilder.CreateIndex(
                name: "idx_canonical_merge_source",
                table: "canonical_product_merges",
                column: "source_canonical_product_id");

            migrationBuilder.CreateIndex(
                name: "idx_canonical_merge_target",
                table: "canonical_product_merges",
                column: "target_canonical_product_id");

            migrationBuilder.CreateIndex(
                name: "IX_listing_match_exclusions_canonical_product_id",
                table: "listing_match_exclusions",
                column: "canonical_product_id");

            migrationBuilder.AddForeignKey(
                name: "FK_canonical_products_canonical_products_merged_into_id",
                table: "canonical_products",
                column: "merged_into_id",
                principalTable: "canonical_products",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_canonical_products_canonical_products_merged_into_id",
                table: "canonical_products");

            migrationBuilder.DropTable(
                name: "canonical_product_identifiers");

            migrationBuilder.DropTable(
                name: "canonical_product_merges");

            migrationBuilder.DropTable(
                name: "listing_match_exclusions");

            migrationBuilder.DropIndex(
                name: "ix_stores_crawler_key",
                table: "stores");

            migrationBuilder.DropIndex(
                name: "uq_stores_domain_country",
                table: "stores");

            migrationBuilder.DropIndex(
                name: "idx_listings_store_last_crawled",
                table: "store_listings");

            migrationBuilder.DropIndex(
                name: "uq_price_period_one_current",
                table: "listing_price_periods");

            migrationBuilder.DropCheckConstraint(
                name: "ck_price_period_price_or_oos",
                table: "listing_price_periods");

            migrationBuilder.DropIndex(
                name: "idx_canonical_merged_into",
                table: "canonical_products");

            migrationBuilder.DropIndex(
                name: "idx_canonical_status",
                table: "canonical_products");

            migrationBuilder.DropColumn(
                name: "crawler_key",
                table: "stores");

            migrationBuilder.DropColumn(
                name: "discovery_interval_hours",
                table: "stores");

            migrationBuilder.DropColumn(
                name: "last_discovery_triggered_at",
                table: "stores");

            migrationBuilder.DropColumn(
                name: "last_refresh_dispatched_at",
                table: "stores");

            migrationBuilder.DropColumn(
                name: "refresh_interval_minutes",
                table: "stores");

            migrationBuilder.DropColumn(
                name: "is_first_party",
                table: "listing_price_periods");

            migrationBuilder.DropColumn(
                name: "is_prime_or_express",
                table: "listing_price_periods");

            migrationBuilder.DropColumn(
                name: "previous_seller_name",
                table: "listing_price_periods");

            migrationBuilder.DropColumn(
                name: "price_changed",
                table: "listing_price_periods");

            migrationBuilder.DropColumn(
                name: "seller_changed",
                table: "listing_price_periods");

            migrationBuilder.DropColumn(
                name: "stock_changed",
                table: "listing_price_periods");

            migrationBuilder.DropColumn(
                name: "merged_into_id",
                table: "canonical_products");

            migrationBuilder.DropColumn(
                name: "status",
                table: "canonical_products");

            migrationBuilder.AlterColumn<decimal>(
                name: "original_price_usd",
                table: "store_listings",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "original_price",
                table: "store_listings",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "current_price_usd",
                table: "store_listings",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "current_price",
                table: "store_listings",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "price_usd",
                table: "listing_price_periods",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "price_change_percent",
                table: "listing_price_periods",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(8,2)",
                oldPrecision: 8,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "price",
                table: "listing_price_periods",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "previous_price_usd",
                table: "listing_price_periods",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "previous_price",
                table: "listing_price_periods",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "original_price_usd",
                table: "listing_price_periods",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "original_price",
                table: "listing_price_periods",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)",
                oldPrecision: 14,
                oldScale: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "brand",
                table: "canonical_products",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_stores_domain",
                table: "stores",
                column: "domain",
                unique: true);
        }
    }
}
