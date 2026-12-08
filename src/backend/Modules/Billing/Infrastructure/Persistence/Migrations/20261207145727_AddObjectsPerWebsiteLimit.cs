using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buildy.Modules.Billing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddObjectsPerWebsiteLimit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ObjectsPerWebsite",
                schema: "billing",
                table: "Plans",
                type: "int",
                nullable: true);

            migrationBuilder.UpdateData(
                schema: "billing",
                table: "Plans",
                keyColumn: "Id",
                keyValue: new Guid("a0b7b177-2df6-45f1-b752-7c42497e9f01"),
                column: "ObjectsPerWebsite",
                value: 400);

            migrationBuilder.UpdateData(
                schema: "billing",
                table: "Plans",
                keyColumn: "Id",
                keyValue: new Guid("a0b7b177-2df6-45f1-b752-7c42497e9f02"),
                column: "ObjectsPerWebsite",
                value: null);

            migrationBuilder.UpdateData(
                schema: "billing",
                table: "Plans",
                keyColumn: "Id",
                keyValue: new Guid("a0b7b177-2df6-45f1-b752-7c42497e9f03"),
                column: "ObjectsPerWebsite",
                value: null);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ObjectsPerWebsite",
                schema: "billing",
                table: "Plans");
        }
    }
}
