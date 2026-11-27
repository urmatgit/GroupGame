from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\src\GroupGame.Infrastructure\Migrations\20261127104615_AddGamePhotos.cs")
text = p.read_text(encoding="utf-8")
if "Backfill legacy CoverImageUrl" not in text:
    old = """            migrationBuilder.CreateIndex(
                name: "IX_GamePhotos_GameId_SortOrder",
                table: "GamePhotos",
                columns: new[] { "GameId", "SortOrder" });"""
    new = """            migrationBuilder.CreateIndex(
                name: "IX_GamePhotos_GameId_SortOrder",
                table: "GamePhotos",
                columns: new[] { "GameId", "SortOrder" });

            // Backfill legacy CoverImageUrl: существующие игры с обложкой получают первую запись галереи.
            migrationBuilder.Sql(\"\"\"
                INSERT INTO "GamePhotos" ("Id", "GameId", "Url", "SortOrder", "CreatedAt")
                SELECT gen_random_uuid(), "Id", "CoverImageUrl", 0, now()
                FROM "Games"
                WHERE "CoverImageUrl" IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM "GamePhotos" p WHERE p."GameId" = "Games"."Id");
                \"\"\");"""
    if old in text:
        text = text.replace(old,new,1)
        p.write_text(text, encoding="utf-8")
        print("migration backfill added")
    else:
        print("WARN migration anchor")
else:
    print("backfill already")