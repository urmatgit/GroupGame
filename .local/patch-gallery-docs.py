from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old,new in pairs:
        if old not in text:
            print("WARN", rel, old[:60].replace("\n"," ")); continue
        text = text.replace(old,new,1); print("OK", rel)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

patch("docs/API.md", [(
    "| POST | `/api/games/{id}/photo` | multipart `file` (jpeg/png/webp/gif ≤5 МБ), организатор/администратор → `{url}`; фото площадки в карточке |",
    "| POST | `/api/games/{id}/photo` | multipart `file` (jpeg/png/webp/gif ≤5 МБ), организатор/администратор → `{url}`; добавляет фото площадки в галерею, первое становится обложкой |\n| POST | `/api/games/{id}/photos/{photoId}/cover` | выбрать фото обложкой каталога → `{url}` |\n| DELETE | `/api/games/{id}/photos/{photoId}` | удалить фото галереи |",
), (
    "`CreateGameRequest`: `{sportId,name,levelId?,venueId?,customAddress?,startDateTimeUtc,durationMinutes,",
    "`GameDto` содержит `coverImageUrl` (обложка каталога) и `photos[]` (галерея площадки: id/url/isCover).\n\n`CreateGameRequest`: `{sportId,format?,name,levelId?,venueId?,customAddress?,startDateTimeUtc,durationMinutes,",
)])

# TZ CR-38
tz = root / "Docs_source" / "Group_Game_Единое_ТЗ_для_ИИ_v4.md"
raw = tz.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
if "CR-38" not in text:
    lines = text.split("\n")
    for i,line in enumerate(lines):
        if line.startswith("| CR-37 |"):
            lines.insert(i+1, "| CR-38 | Несколько фото площадки | Организатор загружает несколько фото события/площадки; выбранное — обложка каталога, остальные — горизонтальная галерея в карточке; клик по фото открывает полноэкранный просмотр; выбор обложки и удаление фото | ✅ |")
            text = "\n".join(lines)
            print("OK CR-38")
            break
tz.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# README screenshots
patch("README.md", [(
    "### Каталог игр на карте",
    "### Галерея фото площадки\n\n![Несколько фото площадки и обложка](docs/screenshots/59-web-game-gallery.png)\n\n![Полноэкранный просмотр фото](docs/screenshots/60-web-game-gallery-fullscreen.png)\n\n### Каталог игр на карте",
)])
print("docs gallery patched")