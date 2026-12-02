using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroupGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GroupBooking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxPlayersPerBooking",
                table: "Games",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "GuestCount",
                table: "GameParticipants",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Games_MaxPlayersPerBooking_Positive",
                table: "Games",
                sql: "\"MaxPlayersPerBooking\" >= 1 AND \"MaxPlayersPerBooking\" <= 20");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Games_MaxPlayersPerBooking_Positive",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "MaxPlayersPerBooking",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "GuestCount",
                table: "GameParticipants");
        }
    }
}
