from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old, new in pairs:
        if old not in text:
            print("WARN", rel, "->", old[:60].replace("\n"," "))
            continue
        text = text.replace(old, new, 1)
        print("OK", rel)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

patch("docs/API.md", [(
    "| GET | `/api/admin/users` | `?search=&role=&status=&page=&pageSize=` |",
    "| GET | `/api/admin/users` | `?search=&role=&status=&page=&pageSize=`; в элементе списка есть `planCode` и `subscription` (тариф, статус, срок `currentPeriodEnd`) |",
)])

# TZ CR-34
tz = root / "Docs_source" / "Group_Game_Единое_ТЗ_для_ИИ_v4.md"
raw = tz.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
if "CR-34" not in text:
    lines = text.split("\n")
    for i, line in enumerate(lines):
        if line.startswith("| CR-33 |"):
            lines.insert(i + 1, "| CR-34 | Пользователи: подписка в списке | В таблице «Пользователи» добавлены колонки «Подписка» (тариф + статус) и «Действует до» (срок); backend отдаёт `planCode` и `subscription` (planCode/planName/status/currentPeriodEnd) в списке `/api/admin/users` | ✅ |")
            text = "\n".join(lines)
            print("OK CR-34")
            break
tz.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# README screenshots section
r = root / "README.md"
raw = r.read_bytes(); rb = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if rb else "utf-8").replace("\r\n", "\n")
anchor = "### Игры\n![Игры](docs/screenshots/03-games.png)"
add = """### Пользователи — подписка

![Подписка в таблице пользователей](docs/screenshots/54-web-users-subscription.png)

### Игры
![Игры](docs/screenshots/03-games.png)"""
if "54-web-users-subscription" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    print("OK README screenshot")
else:
    print("WARN README screenshot")
r.write_bytes((("\ufeff" if rb else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("done")