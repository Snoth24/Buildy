using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buildy.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Status",
                schema: "identity",
                table: "Tenants",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Active"); // existing tenants stay active (SA-03)

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StatusChangedAt",
                schema: "identity",
                table: "Tenants",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StatusChangedByUserId",
                schema: "identity",
                table: "Tenants",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusReason",
                schema: "identity",
                table: "Tenants",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_Status_CreatedAt",
                schema: "identity",
                table: "Tenants",
                columns: new[] { "Status", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tenants_Status_CreatedAt",
                schema: "identity",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "Status",
                schema: "identity",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "StatusChangedAt",
                schema: "identity",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "StatusChangedByUserId",
                schema: "identity",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "StatusReason",
                schema: "identity",
                table: "Tenants");
        }
    }
}
