from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\README.md")
raw = p.read_bytes().decode("utf-8")
anchor = "## Архитектура и документация"
block = """## Логотип и брендинг

Единый логотип Group Games используется в обоих клиентах:

* веб-панель: `apps/admin-web/public/brand/` — `logo-64/192/512.png`, `favicon-32.png`,
  `apple-touch-icon.png`, `manifest.webmanifest`; встроен в сайдбар, экран входа, загрузочный экран
  и favicon;
* мобильный клиент: `apps/mobile/assets/` — `icon.png` (1024), `adaptive-icon.png` (Android),
  `splash-icon.png`, `logo.png`, `favicon.png`; используется как иконка приложения, splash,
  шапка экранов авторизации и брендинг онбординга;
* сборка мобильного клиента — **только вручную**: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\build-apk.ps1`
  (см. раздел «Сборка APK для установки на телефон»).

"""
if "## Логотип и брендинг" not in raw:
    raw = raw.replace(anchor, block + anchor, 1)
    p.write_bytes(raw.encode("utf-8"))
    print("OK branding section added")
else:
    print("already present")