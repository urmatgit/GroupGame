from pathlib import Path
p = next(Path(r"C:\Git\My\GroupGame\src\GroupGame.Infrastructure\Migrations").glob("*_AddGameFormatAndCoverImage.cs"))
text = p.read_text(encoding="utf-8")
text = text.replace('''                nullable: false,
                defaultValue: "");''', '''                nullable: false,
                defaultValue: "Game");''')
text = text.replace('''                defaultValue: "Game");
        }''', '''                defaultValue: "Game");

            // Существующие игры получают формат Game (до появления универсальных форматов).
            migrationBuilder.Sql("UPDATE \\"Games\\" SET \\"Format\\" = 'Game' WHERE \\"Format\\" = '' OR \\"Format\\" IS NULL");
        }''')
p.write_text(text, encoding="utf-8")
print("migration default fixed", p.name)