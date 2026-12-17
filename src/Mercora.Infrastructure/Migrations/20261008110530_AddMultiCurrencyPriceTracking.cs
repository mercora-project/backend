using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercora.Infrastructure.Migrations
{
    public partial class AddMultiCurrencyPriceTracking : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "current_price_aed",
                table: "store_listings",
                newName: "current_price");

            migrationBuilder.RenameColumn(
                name: "original_price_aed",
                table: "store_listings",
                newName: "original_price");

            migrationBuilder.AddColumn<string>(
                name: "currency",
                table: "store_listings",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "AED");

            migrationBuilder.AddColumn<decimal>(
                name: "current_price_usd",
                table: "store_listings",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "original_price_usd",
                table: "store_listings",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.RenameColumn(
                name: "price_aed",
                table: "listing_price_periods",
                newName: "price");

            migrationBuilder.RenameColumn(
                name: "original_price_aed",
                table: "listing_price_periods",
                newName: "original_price");

            migrationBuilder.RenameColumn(
                name: "previous_price_aed",
                table: "listing_price_periods",
                newName: "previous_price");

            migrationBuilder.AddColumn<string>(
                name: "currency",
                table: "listing_price_periods",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "AED");

            migrationBuilder.AddColumn<decimal>(
                name: "price_usd",
                table: "listing_price_periods",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "original_price_usd",
                table: "listing_price_periods",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "previous_price_usd",
                table: "listing_price_periods",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "fx_rate_used",
                table: "listing_price_periods",
                type: "numeric(12,6)",
                precision: 12,
                scale: 6,
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "currency",
                table: "store_listings");

            migrationBuilder.DropColumn(
                name: "current_price_usd",
                table: "store_listings");

            migrationBuilder.DropColumn(
                name: "original_price_usd",
                table: "store_listings");

            migrationBuilder.RenameColumn(
                name: "current_price",
                table: "store_listings",
                newName: "current_price_aed");

            migrationBuilder.RenameColumn(
                name: "original_price",
                table: "store_listings",
                newName: "original_price_aed");

            migrationBuilder.DropColumn(
                name: "currency",
                table: "listing_price_periods");

            migrationBuilder.DropColumn(
                name: "price_usd",
                table: "listing_price_periods");

            migrationBuilder.DropColumn(
                name: "original_price_usd",
                table: "listing_price_periods");

            migrationBuilder.DropColumn(
                name: "previous_price_usd",
                table: "listing_price_periods");

            migrationBuilder.DropColumn(
                name: "fx_rate_used",
                table: "listing_price_periods");

            migrationBuilder.RenameColumn(
                name: "price",
                table: "listing_price_periods",
                newName: "price_aed");

            migrationBuilder.RenameColumn(
                name: "original_price",
                table: "listing_price_periods",
                newName: "original_price_aed");

            migrationBuilder.RenameColumn(
                name: "previous_price",
                table: "listing_price_periods",
                newName: "previous_price_aed");
        }
    }
}
