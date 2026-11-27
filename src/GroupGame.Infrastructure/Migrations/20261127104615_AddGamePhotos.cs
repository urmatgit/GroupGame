using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroupGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGamePhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GamePhotos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GameId = table.Column<Guid>(type: "uuid", nullable: false),
                    Url = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GamePhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GamePhotos_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GamePhotos_GameId_SortOrder",
                table: "GamePhotos",
                columns: new[] { "GameId", "SortOrder" });

            // Backfill legacy CoverImageUrl: существующие игры с обложкой получают первую запись галереи.
            migrationBuilder.Sql("""
                INSERT INTO "GamePhotos" ("Id", "GameId", "Url", "SortOrder", "CreatedAt")
                SELECT gen_random_uuid(), "Id", "CoverImageUrl", 0, now()
                FROM "Games"
                WHERE "CoverImageUrl" IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM "GamePhotos" p WHERE p."GameId" = "Games"."Id");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GamePhotos");
        }
    }
}
