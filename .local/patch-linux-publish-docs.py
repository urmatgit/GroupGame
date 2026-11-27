from pathlib import Path

# ---------- 1. publish script: не удалять web при -SkipWeb ----------
p = Path(r"C:\Git\My\GroupGame\scripts\publish-production.ps1")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
text = text.replace(
    "if (Test-Path $apiOut) { Remove-Item $apiOut -Recurse -Force }\nif (Test-Path $webOut) { Remove-Item $webOut -Recurse -Force }\n",
    "if (Test-Path $apiOut) { Remove-Item $apiOut -Recurse -Force }\n", 1)
text = text.replace(
    "if (-not $SkipWeb) {\n    Write-Step \"Собираю admin-web (VITE_API_BASE_URL=$ApiBaseUrl) ...\"",
    "if (-not $SkipWeb) {\n    if (Test-Path $webOut) { Remove-Item $webOut -Recurse -Force }\n    Write-Step \"Собираю admin-web (VITE_API_BASE_URL=$ApiBaseUrl) ...\"", 1)
p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("OK publish script SkipWeb fix")

# ---------- 2. docs/DEPLOYMENT.md ----------
d = Path(r"C:\Git\My\GroupGame\docs\DEPLOYMENT.md")
text = d.read_bytes().decode("utf-8").replace("\r\n", "\n")

# artifacts table: backend now linux
text = text.replace(
    "| `artifacts/production/api` | опубликованный ASP.NET Core backend (Release) | сервер приложений / IIS / Windows-служба / systemd |",
    "| `artifacts/production/api` | ASP.NET Core backend (Release), собран под **linux-x64 self-contained** | VPS с Ubuntu (systemd), .NET runtime не требуется |")

# VPS build note
text = text.replace(
    "- **Сборка:** backend/web лучше собирать локально/в CI и загружать артефакты (runtime на VPS ≈150 МБ).\n  Если собирать на VPS — временно нужен .NET SDK и больше RAM/CPU; Android APK на VPS не собирается.",
    "- **Сборка:** backend/web собираются локально/в CI **сразу под linux-x64 self-contained**\n  (`scripts\\publish-production.ps1`) и загружаются на VPS — .NET runtime на сервере не нужен,\n  деплой = копирование папки. Если собирать на VPS — временно нужен .NET SDK и больше RAM/CPU;\n  Android APK на VPS не собирается.")

# migrations bundle: linux RID
text = text.replace(
    "dotnet ef migrations bundle -p src/GroupGame.Infrastructure -s src/GroupGame.Api `\n    -c Release -o artifacts/production/api/efbundle.exe --self-contained",
    "dotnet ef migrations bundle -p src/GroupGame.Infrastructure -s src/GroupGame.Api `\n    -c Release -r linux-x64 --self-contained -o artifacts/production/efbundle")

# section 3.1 publish command + options
text = text.replace(
    "Скрипт:\n\n- собирает backend в Release (`dotnet publish`) → `artifacts/production/api`;",
    "По умолчанию backend собирается **сразу под Linux**: `linux-x64`, `self-contained` (ELF-бинарник\n`GroupGame.Api` + `.so`, runtime на VPS не нужен). Скрипт:\n\n- собирает backend в Release (`dotnet publish`) → `artifacts/production/api`;")
text = text.replace(
    "Для другой платформы/self-contained:\n\n```powershell\n... -Runtime linux-x64 -SelfContained        # или win-x64\n```",
    "Полезные варианты:\n\n```powershell\n# ускоренный холодный старт (ReadyToRun, cross-compile с Windows работает)\n... -ReadyToRun\n\n# framework-dependent (меньше размер, нужен aspnetcore-runtime-10.0 на VPS)\n... -SelfContained $false\n\n# ARM-сервер\n... -Runtime linux-arm64\n```")

# systemd ExecStart for self-contained
text = text.replace(
    "ExecStart=/usr/bin/dotnet /opt/groupgame/api/GroupGame.Api.dll --urls https://0.0.0.0:443",
    "# self-contained публикация (по умолчанию):\nExecStart=/opt/groupgame/api/GroupGame.Api --urls https://127.0.0.1:5443\n# framework-dependent (-SelfContained $false):\n# ExecStart=/usr/bin/dotnet /opt/groupgame/api/GroupGame.Api.dll --urls https://127.0.0.1:5443")

d.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
print("OK DEPLOYMENT.md updated")

# ---------- 3. README ----------
r = Path(r"C:\Git\My\GroupGame\README.md")
text = r.read_bytes().decode("utf-8").replace("\r\n", "\n")
old = """# backend + web (Production-режим, БД GroupeGameBase, без симулятора оплаты)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\publish-production.ps1 `
    -ApiBaseUrl https://api.<домен> -ForceStopApi"""
new = """# backend сразу под Linux (linux-x64 self-contained) + web (Production-режим)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\publish-production.ps1 `
    -ApiBaseUrl https://api.<домен> -ForceStopApi
# опционально: -ReadyToRun (быстрее старт), -SelfContained $false (нужен .NET runtime на VPS)"""
if old in text:
    text = text.replace(old, new, 1)
    print("OK README command")
else:
    print("WARN README command")
r.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))

# ---------- 4. TZ v4 §28: добавить publish-команду ----------
tz = Path(r"C:\Git\My\GroupGame\Docs_source\Group_Game_Единое_ТЗ_для_ИИ_v4.md")
text = tz.read_bytes().decode("utf-8").replace("\r\n", "\n")
anchor = "# OpenAPI\npowershell -NoProfile -ExecutionPolicy Bypass -File scripts\\export-openapi.ps1"
add = """# Production-артефакты: backend linux-x64 self-contained + web (см. docs/DEPLOYMENT.md)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\publish-production.ps1 -ApiBaseUrl https://api.<домен> -ForceStopApi

# OpenAPI
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\export-openapi.ps1"""
if "scripts\\publish-production.ps1" not in text and anchor in text:
    text = text.replace(anchor, add, 1)
    print("OK TZ publish command")
else:
    print("WARN TZ anchor/publish")
tz.write_bytes(text.replace("\n", "\r\n").encode("utf-8"))
print("done")
