using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercora.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMultiTenantUserOrganizationAndRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "organization_id",
                table: "users",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "role",
                table: "users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Member");

            migrationBuilder.CreateIndex(
                name: "idx_users_organization_id",
                table: "users",
                column: "organization_id");

            migrationBuilder.AddForeignKey(
                name: "FK_users_organizations_organization_id",
                table: "users",
                column: "organization_id",
                principalTable: "organizations",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_users_organizations_organization_id",
                table: "users");

            migrationBuilder.DropIndex(
                name: "idx_users_organization_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "organization_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "role",
                table: "users");
        }
    }
}
