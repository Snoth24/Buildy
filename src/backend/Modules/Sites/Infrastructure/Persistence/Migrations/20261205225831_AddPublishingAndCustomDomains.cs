using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buildy.Modules.Sites.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPublishingAndCustomDomains : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Websites_CustomDomain",
                schema: "sites",
                table: "Websites");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CustomDomainVerifiedAtUtc",
                schema: "sites",
                table: "Websites",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublishedSnapshotJson",
                schema: "sites",
                table: "Websites",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Websites_CustomDomain",
                schema: "sites",
                table: "Websites",
                column: "CustomDomain",
                unique: true,
                filter: "[CustomDomain] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Websites_CustomDomain",
                schema: "sites",
                table: "Websites");

            migrationBuilder.DropColumn(
                name: "CustomDomainVerifiedAtUtc",
                schema: "sites",
                table: "Websites");

            migrationBuilder.DropColumn(
                name: "PublishedSnapshotJson",
                schema: "sites",
                table: "Websites");

            migrationBuilder.CreateIndex(
                name: "IX_Websites_CustomDomain",
                schema: "sites",
                table: "Websites",
                column: "CustomDomain");
        }
    }
}
