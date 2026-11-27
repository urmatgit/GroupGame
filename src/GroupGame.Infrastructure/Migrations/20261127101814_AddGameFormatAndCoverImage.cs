using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroupGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGameFormatAndCoverImage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CoverImageUrl",
                table: "Games",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Format",
                table: "Games",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Game");

            // Существующие игры получают формат Game (до появления универсальных форматов).
            migrationBuilder.Sql("UPDATE \"Games\" SET \"Format\" = 'Game' WHERE \"Format\" = '' OR \"Format\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CoverImageUrl",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "Format",
                table: "Games");
        }
    }
}
