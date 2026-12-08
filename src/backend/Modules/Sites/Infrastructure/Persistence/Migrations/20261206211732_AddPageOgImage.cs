using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Buildy.Modules.Sites.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPageOgImage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OgImageUrl",
                schema: "sites",
                table: "Pages",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OgImageUrl",
                schema: "sites",
                table: "Pages");
        }
    }
}
