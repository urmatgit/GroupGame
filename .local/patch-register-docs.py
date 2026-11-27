from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old,new in pairs:
        if old not in text:
            print("WARN", rel, old[:60]); continue
        text = text.replace(old,new,1); print("OK", rel)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

patch("README.md", [(
    "### Кабинет игрока",
    "### Регистрация игрока (веб)\n\n![Страница регистрации](docs/screenshots/63-web-registration.png)\n\n### Кабинет игрока",
)])

# TZ CR-39
tz = root / "Docs_source" / "Group_Game_Единое_ТЗ_для_ИИ_v4.md"
raw = tz.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
if "CR-39" not in text:
    lines = text.split("\n")
    for i,line in enumerate(lines):
        if line.startswith("| CR-38 |"):
            lines.insert(i+1, "| CR-39 | Веб-регистрация игрока | На странице входа — ссылка «Зарегистрироваться»; форма регистрации (имя, фамилия, email, город, пароль с подтверждением, валидация) вызывает `POST /api/auth/register`, сохраняет сессию и ведёт в каталог; серверная политика пароля 8+ символов с буквой и цифрой | ✅ |")
            text = "\n".join(lines)
            print("OK CR-39")
            break
tz.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("registration docs patched")