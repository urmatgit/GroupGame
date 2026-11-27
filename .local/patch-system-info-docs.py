from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old, new in pairs:
        if old not in text:
            print("WARN", rel, "->", old[:50].replace("\n"," "))
            continue
        text = text.replace(old, new, 1)
        print("OK", rel)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# API.md: public system info endpoint
patch("docs/API.md", [(
    "| POST | `/api/auth/logout` | `{refreshToken}` — отзыв текущей сессии |",
    "| POST | `/api/auth/logout` | `{refreshToken}` — отзыв текущей сессии |\n"
    "| GET | `/api/system/info` | анонимный: режим API `{environment, demoAccessEnabled, demoAccounts[]}`; в Production демо-учётки не отдаются (`demoAccessEnabled=false`, пустой список) |",
)])

# TZ v4: CR-32 + auth section paragraph
tz = root / "Docs_source" / "Group_Game_Единое_ТЗ_для_ИИ_v4.md"
raw = tz.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
cr31 = "| CR-31 | Каталог игр: список и карта |"
# append CR-32 after CR-31 full row (find line and insert after it)
lines = text.split("\n")
for i, line in enumerate(lines):
    if line.startswith("| CR-31 |"):
        lines.insert(i + 1, "| CR-32 | В Production не показывать демо-доступы | Страница входа получает режим API через анонимный `GET /api/system/info`; в Production `demoAccessEnabled=false` и пустой список — блок «Демо-доступы» не рендерится. Демо-логины/пароли отдаются только Development/Test; mock-модуль грузится лениво, в production JS-бандле паролей нет | ✅ |")
        text = "\n".join(lines)
        print("OK CR-32")
        break

anchor = """**Функции:** регистрация email+пароль; вход; refresh-ротация; выход из текущей сессии; выход со всех
устройств; просмотр/отзыв активных сессий; восстановление пароля (токен на email); удаление аккаунта
(анонимизация с сохранением обязательных записей). Телефон/OTP — расширение."""
add = anchor + """

**Режим и демо-доступы.** Страница входа запрашивает анонимный `GET /api/system/info`:
`{environment, demoAccessEnabled, demoAccounts}`. Блок «Демо-доступы» показывается только если API
разрешил демо (`Development`/`Test`); в **Production** `demoAccessEnabled=false`, список пуст и блок
скрыт, а демо-логины/пароли не попадают в production JS-бандл (mock-API подгружается лениво)."""
if "GET /api/system/info" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    print("OK TZ auth")
else:
    print("WARN TZ auth")
tz.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# DEPLOYMENT smoke
patch("docs/DEPLOYMENT.md", [(
    "2. Вход администратора (`Seed__AdminEmail`) в `https://app.<домен>`.",
    "2. Вход администратора (`Seed__AdminEmail`) в `https://app.<домен>`; на странице входа в Production\n   блок «Демо-доступы» отсутствует.",
)])

# README: production rules + login screenshot
patch("README.md", [
    (
        "- В Production демо-пользователи/игры не создаются: сидируются только роли, права, тарифы и\n  администратор из `Seed__AdminEmail` / `Seed__AdminPassword` (если заданы).",
        "- В Production демо-пользователи/игры не создаются: сидируются только роли, права, тарифы и\n  администратор из `Seed__AdminEmail` / `Seed__AdminPassword` (если заданы). Страница входа в\n  Production **не показывает демо-доступы** (`GET /api/system/info` отдаёт их только вне Production).",
    ),
    (
        "### HTTPS\n\n![HTTPS-дашборд](docs/screenshots/46-web-https-dashboard.png)",
        "### HTTPS\n\n![HTTPS-дашборд](docs/screenshots/46-web-https-dashboard.png)\n\n### Вход в Production (без демо-доступов)\n\n![Страница входа в Production](docs/screenshots/53-web-login-production.png)",
    ),
])
print("done")