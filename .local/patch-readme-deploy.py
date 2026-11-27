from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\README.md")
text = p.read_bytes().decode("utf-8").replace("\r\n", "\n")

anchor = "#### Сборка APK для установки на телефон"
section = """### 5. Публикация в Production

Пошаговая инструкция — [`docs/DEPLOYMENT.md`](docs/DEPLOYMENT.md). Кратко:

```powershell
# backend + web (Production-режим, БД GroupeGameBase, без симулятора оплаты)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\publish-production.ps1 `
    -ApiBaseUrl https://api.<домен> -ForceStopApi

# Android AAB для Google Play — только вручную, с release-keystore
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\build-apk.ps1 `
    -Production -ApiUrl https://api.<домен> `
    -KeystorePath .local\\release\\groupgame-release.keystore `
    -KeystorePassword <pass> -KeyAlias groupgame -KeyPassword <pass> `
    -VersionCode 2 -Format aab -Clean
```

В Production действуют: `ASPNETCORE_ENVIRONMENT=Production`, база только `GroupeGameBase`,
демо-данные не создаются, симулятор оплаты запрещён (`Payments:Provider=Disabled`),
секреты — только через переменные окружения. Подробный чек-лист, миграции, HTTPS/reverse-proxy,
публикация в Google Play/TestFlight и откат — в `docs/DEPLOYMENT.md`.

"""
if "### 5. Публикация в Production" not in text and anchor in text:
    text = text.replace(anchor, section + anchor, 1)
    print("OK README production section")
else:
    print("WARN README anchor")

row_anchor = "| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | слои, диаграммы, ключевые сценарии, безопасность, эксплуатация |"
row = "| [`docs/DEPLOYMENT.md`](docs/DEPLOYMENT.md) | публикация в Production: backend, web, БД, Android AAB, Google Play, откат |\n" + row_anchor
if "docs/DEPLOYMENT.md" not in text and row_anchor in text:
    text = text.replace(row_anchor, row, 1)
    print("OK README docs row")
else:
    print("WARN README docs row")

p.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
print("done")