using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroupGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SubscriptionPaymentApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ConfirmedAt",
                table: "Subscriptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ConfirmedByUserId",
                table: "Subscriptions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PaidAt",
                table: "Subscriptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Subscriptions_ConfirmedByUserId",
                table: "Subscriptions",
                column: "ConfirmedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Subscriptions_Status_PaidAt",
                table: "Subscriptions",
                columns: new[] { "Status", "PaidAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_Subscriptions_Users_ConfirmedByUserId",
                table: "Subscriptions",
                column: "ConfirmedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Subscriptions_Users_ConfirmedByUserId",
                table: "Subscriptions");

            migrationBuilder.DropIndex(
                name: "IX_Subscriptions_ConfirmedByUserId",
                table: "Subscriptions");

            migrationBuilder.DropIndex(
                name: "IX_Subscriptions_Status_PaidAt",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "ConfirmedAt",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "ConfirmedByUserId",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "PaidAt",
                table: "Subscriptions");
        }
    }
}
