using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroupGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ReliabilityAndAutoBlacklist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BlacklistReason",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "BlacklistedAt",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ConsecutiveAttended",
                table: "Users",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ConsecutiveNoShow",
                table: "Users",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsBlacklisted",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Reliability",
                table: "Users",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<Guid>(
                name: "OwnerUserId",
                table: "BlacklistEntries",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<bool>(
                name: "IsAutomatic",
                table: "BlacklistEntries",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BlacklistReason",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "BlacklistedAt",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ConsecutiveAttended",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ConsecutiveNoShow",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "IsBlacklisted",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "Reliability",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "IsAutomatic",
                table: "BlacklistEntries");

            migrationBuilder.AlterColumn<Guid>(
                name: "OwnerUserId",
                table: "BlacklistEntries",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
