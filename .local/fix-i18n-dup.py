from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def remove(rel, needle):
    p = root / rel
    text = p.read_text(encoding="utf-8")
    if needle in text:
        text = text.replace(needle, "", 1)
        p.write_text(text, encoding="utf-8")
        print("OK", rel)
    else:
        print("WARN", rel)

remove("apps/admin-web/src/i18n/ru.ts", "      noSubscription: 'Нет подписки',\n")
remove("apps/admin-web/src/i18n/locales/ky.ts", "  'pages.users.noSubscription': 'Жазылуу жок',\n")
remove("apps/admin-web/src/i18n/locales/en.ts", "  'pages.users.noSubscription': 'No subscription',\n")