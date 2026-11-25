using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroupGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPersonalVenues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OwnerUserId",
                table: "Venues",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Venues_OwnerUserId",
                table: "Venues",
                column: "OwnerUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Venues_Users_OwnerUserId",
                table: "Venues",
                column: "OwnerUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Venues_Users_OwnerUserId",
                table: "Venues");

            migrationBuilder.DropIndex(
                name: "IX_Venues_OwnerUserId",
                table: "Venues");

            migrationBuilder.DropColumn(
                name: "OwnerUserId",
                table: "Venues");
        }
    }
}
