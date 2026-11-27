from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    text = p.read_text(encoding="utf-8")
    for old,new in pairs:
        if old not in text:
            print("WARN", rel, old[:60].replace("\n"," ")); continue
        text = text.replace(old,new,1); print("OK", rel)
    p.write_text(text, encoding="utf-8")

# types: keep optional to avoid breaking fixtures/mocks
patch("apps/admin-web/src/api/types.ts", [
 ("  /** URL фото площадки/обложки, загруженного организатором. */\n  coverImageUrl: string | null;\n  /** Формат события (по умолчанию Game). */\n  format: GameFormat;",
  "  /** URL фото площадки/обложки, загруженного организатором. */\n  coverImageUrl?: string | null;\n  /** Формат события (по умолчанию Game). */\n  format?: GameFormat;"),
])

# tile/detail fallbacks
patch("apps/admin-web/src/pages/player/GameTile.tsx", [
 ("{FORMAT_LABEL[game.format] ?? game.format}", "{FORMAT_LABEL[game.format ?? 'Game'] ?? game.format}"),
])
patch("apps/admin-web/src/pages/player/PlayerGamePage.tsx", [
 ("<Badge tone=\"info\">{FORMAT_LABEL[game.format] ?? game.format}</Badge>",
  "<Badge tone=\"info\">{FORMAT_LABEL[game.format ?? 'Game'] ?? game.format}</Badge>"),
])

# remove duplicated title/subtitle keys in ky/en (only keep format/hint additions)
for rel in ("apps/admin-web/src/i18n/locales/en.ts", "apps/admin-web/src/i18n/locales/ky.ts"):
    p = root / rel
    text = p.read_text(encoding="utf-8")
    lines = text.splitlines()
    keep = []
    seen = set()
    for line in lines:
        key = None
        stripped = line.strip()
        if stripped.startswith("'player.create.title'") or stripped.startswith("'player.create.subtitle'"):
            key = stripped.split(":", 1)[0]
        if key and key in seen:
            continue
        if key:
            seen.add(key)
        keep.append(line)
    p.write_text("\n".join(keep) + "\n", encoding="utf-8")
    print("cleaned", rel)