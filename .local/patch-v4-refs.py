from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")


def patch(path: Path, replacements, label: str):
    text = path.read_bytes().decode("utf-8").replace("\r\n", "\n")
    for old, new in replacements:
        old = old.replace("\r\n", "\n")
        new = new.replace("\r\n", "\n")
        if old not in text:
            print(f"WARN {label}: not found -> {old[:60]!r}")
            continue
        text = text.replace(old, new, 1)
        print(f"OK {label}: replaced")
    path.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))


patch(root / "AGENTS.md", [(
    "`Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v3.md` (ТЗ v3.0). При конфликте: ТЗ → этот файл → остальное.",
    "`Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v4.md` (ТЗ v4.0, актуальное; v3.0 — архив). "
    "При конфликте: ТЗ → этот файл → остальное.",
)], "AGENTS.md")

patch(root / "docs" / "ARCHITECTURE.md", [(
    "Требования — `Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v3.md`.",
    "Требования — `Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v4.md` (актуальное ТЗ; v3.0 — архив).",
)], "ARCHITECTURE.md")

patch(root / "docs" / "DATABASE.md", [(
    "| Требование ТЗ | ТЗ v3.0 §19/§22: PostgreSQL, никакого SQLite (проверяется `ArchitectureTests`). |",
    "| Требование ТЗ | ТЗ v4.0 §22: PostgreSQL, никакого SQLite (проверяется `ArchitectureTests`). |",
)], "DATABASE.md")

patch(root / "README.md", [(
    "Реализация технического задания `Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v3.md` (ТЗ v3.0):",
    "Реализация технического задания [`Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v4.md`](Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v4.md) (ТЗ v4.0; v3.0 — архив):",
), (
    "| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | слои, диаграммы, ключевые сценарии, безопасность, эксплуатация |",
    "| [`Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v4.md`](Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v4.md) | актуальное единое ТЗ v4.0: требования, режимы запуска, реестр замечаний и дополнений |\n"
    "| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | слои, диаграммы, ключевые сценарии, безопасность, эксплуатация |",
)], "README.md")

print("done")
