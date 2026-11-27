from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    text = p.read_text(encoding="utf-8")
    for old,new in pairs:
        if old not in text:
            print("WARN", rel, old[:50]); continue
        text = text.replace(old,new,1); print("OK", rel)
    p.write_text(text, encoding="utf-8")

patch("apps/admin-web/src/i18n/ru.ts", [(
    "      profile: {\n      title: 'Мой профиль'," if False else "    profile: {\n      title: 'Мой профиль',",
    "    profile: {\n      title: 'Мой профиль',\n      changePhoto: 'Сменить фото',",
)])
patch("apps/admin-web/src/i18n/locales/en.ts", [(
    "'player.profile.title': 'My profile',",
    "'player.profile.title': 'My profile',\n  'player.profile.changePhoto': 'Change photo',",
)])
patch("apps/admin-web/src/i18n/locales/ky.ts", [(
    "'player.profile.title': 'Менин профилим',",
    "'player.profile.title': 'Менин профилим',\n  'player.profile.changePhoto': 'Сүрөттү алмаштыруу',",
)])
print("changePhoto keys")