from pathlib import Path

p = Path(r"C:\Git\My\GroupGame\scripts\publish-production.ps1")
raw = p.read_bytes()
bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")

# header
old = """#   1. Собирает backend в Release и публикует его в artifacts\\production\\api
#      (framework-dependent по умолчанию; -Runtime win-x64 -SelfContained — self-contained)."""
new = """#   1. Собирает backend в Release СРАЗУ ПОД LINUX и публикует в artifacts\\production\\api:
#      по умолчанию linux-x64 + self-contained (VPS не требует установленного .NET runtime,
#      деплой = копирование папки; -SelfContained:$false — framework-dependent)
#      -ReadyToRun — ускорение холодного старта, -Runtime linux-arm64 — для ARM-сервера."""
text = text.replace(old, new, 1)

# params
old = """    [string]$OutputDir = 'artifacts\\production',
    [string]$Runtime = '',
    [switch]$SelfContained,
    [switch]$SkipWeb,
    [switch]$ForceStopApi
)"""
new = """    [string]$OutputDir = 'artifacts\\production',
    [string]$Runtime = 'linux-x64',
    [bool]$SelfContained = $true,
    [bool]$ReadyToRun = $false,
    [switch]$SkipWeb,
    [switch]$ForceStopApi
)"""
text = text.replace(old, new, 1)

# validation block
old = """$ApiBaseUrl = $ApiBaseUrl.TrimEnd('/')
if ($Runtime -and -not $SelfContained) {
    Write-Output 'ВНИМАНИЕ: указан -Runtime без -SelfContained — публикация будет framework-dependent под выбранный RID.'
}
"""
new = """$ApiBaseUrl = $ApiBaseUrl.TrimEnd('/')
if ($Runtime -and $Runtime -notmatch '^(linux|win|osx)-(x64|arm64|arm|x86)$') {
    throw "Неизвестный RID: $Runtime. Ожидается, например, linux-x64 или linux-arm64."
}
if ($SelfContained -and -not $Runtime) {
    throw 'Для self-contained публикации укажите -Runtime (по умолчанию linux-x64).'
}
if ($Runtime) {
    Write-Output "Цель публикации: $Runtime, $(if ($SelfContained) { 'self-contained' } else { 'framework-dependent' })$(if ($ReadyToRun) { ', ReadyToRun' } else { '' })."
}
"""
text = text.replace(old, new, 1)

# publish args
old = """$publishArgs = @('publish', $apiProject, '-c', 'Release', '--nologo', '-o', $apiOut,
    '-p:UseSharedCompilation=false')
if ($Runtime) { $publishArgs += @('-r', $Runtime) }
$publishArgs += $(if ($SelfContained) { '--self-contained' } else { '--no-self-contained' })
"""
new = """$publishArgs = @('publish', $apiProject, '-c', 'Release', '--nologo', '-o', $apiOut,
    '-p:UseSharedCompilation=false', '-p:ServerGarbageCollection=true', '-p:PublishTrimmed=false')
if ($Runtime) { $publishArgs += @('-r', $Runtime) }
$publishArgs += $(if ($SelfContained) { '--self-contained' } else { '--no-self-contained' })
if ($ReadyToRun) { $publishArgs += @('-p:PublishReadyToRun=true') }
"""
text = text.replace(old, new, 1)

# artifact validation + runtime hint
old = """$apiDll = Join-Path $apiOut 'GroupGame.Api.dll'
if (-not (Test-Path $apiDll)) { throw "В $apiOut нет GroupGame.Api.dll" }
"""
new = """$apiDll = Join-Path $apiOut 'GroupGame.Api.dll'
if (-not (Test-Path $apiDll)) { throw "В $apiOut нет GroupGame.Api.dll" }

if ($Runtime -like 'linux-*') {
    if (Test-Path (Join-Path $apiOut 'GroupGame.Api.exe')) {
        throw 'В linux-публикации найден GroupGame.Api.exe — проверьте RID.'
    }
    if ($SelfContained) {
        $nativeLibs = Get-ChildItem $apiOut -Filter '*.so' -ErrorAction SilentlyContinue
        if (-not $nativeLibs) { throw 'В self-contained linux-публикации нет нативных .so библиотек (неверный RID?).' }
        if (-not (Test-Path (Join-Path $apiOut 'GroupGame.Api'))) {
            throw 'В self-contained linux-публикации нет исполняемого файла GroupGame.Api.'
        }
    }
    Write-Step 'Публикация собрана для Linux (исполняемый файл GroupGame.Api, нативные .so).'
}
"""
text = text.replace(old, new, 1)

# final hints (replace tail block)
old = """Write-Output ''
Write-Output 'Перед публикацией (подробно — docs/DEPLOYMENT.md):'
Write-Output '  1. PostgreSQL: создайте БД GroupeGameBase и выполните миграции:'
Write-Output '     $env:ConnectionStrings__Default="Host=...;Database=GroupeGameBase;Username=...;Password=..."'
Write-Output '     dotnet ef database update -p src/GroupGame.Infrastructure -s src/GroupGame.Api --no-build -c Release'
Write-Output '  2. Переменные окружения на сервере (обязательные):'"""
new = """Write-Output ''
Write-Output 'Перед публикацией (подробно — docs/DEPLOYMENT.md):'
Write-Output '  1. PostgreSQL: создайте БД GroupeGameBase и примените миграции.'
Write-Output '     Для сервера без .NET SDK удобнее bundle, собранный под Linux:'
Write-Output '       dotnet ef migrations bundle -p src/GroupGame.Infrastructure -s src/GroupGame.Api -c Release `'
Write-Output '           -r linux-x64 --self-contained -o artifacts/production/efbundle'
Write-Output '  2. Переменные окружения на сервере (обязательные):'"""
text = text.replace(old, new, 1)

old = """Write-Output '  6. APK/AAB для сторов — только вручную: scripts\\build-apk.ps1 -Production -KeystorePath ... -Format aab'"""
new = """Write-Output "  6. Запуск на VPS: $(if ($SelfContained) { 'копируйте папку и запускайте ./GroupGame.Api (runtime не нужен);' } else { 'установите aspnetcore-runtime-10.0 и запускайте dotnet GroupGame.Api.dll;' })"
Write-Output '     systemd/nginx-пример — docs/DEPLOYMENT.md §3.3–3.4.'
Write-Output '  7. APK/AAB для сторов — только вручную: scripts\\build-apk.ps1 -Production -KeystorePath ... -Format aab'"""
text = text.replace(old, new, 1)

p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("publish-production.ps1 updated; size", p.stat().st_size)
