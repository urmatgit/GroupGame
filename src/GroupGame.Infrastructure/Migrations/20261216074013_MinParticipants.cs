using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroupGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MinParticipants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MinParticipants",
                table: "Games",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Games_MinParticipants_Range",
                table: "Games",
                sql: "\"MinParticipants\" >= 0 AND \"MinParticipants\" <= \"MaxPlayers\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Games_MinParticipants_Range",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "MinParticipants",
                table: "Games");
        }
    }
}
