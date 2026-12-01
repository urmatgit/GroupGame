# Готовит production-артефакты backend и веб-приложения для публикации.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish-production.ps1 `
#       -ApiBaseUrl https://api.groupgame.example
#
# Что делает:
#   1. Собирает backend в Release СРАЗУ ПОД LINUX и публикует в artifacts\production\api:
#      по умолчанию linux-x64 + self-contained (VPS не требует установленного .NET runtime,
#      деплой = копирование папки; -SelfContained:$false — framework-dependent)
#      -ReadyToRun — ускорение холодного старта, -Runtime linux-arm64 — для ARM-сервера.
#   2. Проверяет, что опубликованный appsettings.Production.json соответствует рабочему режиму
#      (Payments:Provider != Simulated; сейчас временно Disabled — внешний провайдер ещё не выбран,
#      после подключения — <провайдер>; пустой Jwt:SigningKey; AutoMigrate=false).
#   3. Собирает admin-web с VITE_API_BASE_URL=<ApiBaseUrl> и копирует dist в artifacts\production\web.
#   4. Печатает чек-лист публикации (секреты окружения, миграции, HTTPS, seed администратора).
#
# Тесты в публикацию не входят: перед релизом прогоните scripts\test.ps1 (unit + integration).
# APK/AAB собирается отдельно и только вручную (scripts\build-apk.ps1 -Production ...).
param(
    [Parameter(Mandatory = $true)]
    [string]$ApiBaseUrl,
    [string]$OutputDir = 'artifacts\production',
    [string]$Runtime = 'linux-x64',
    [bool]$SelfContained = $true,
    [switch]$ReadyToRun,
    [switch]$SkipWeb,
    [switch]$ForceStopApi
)
. (Join-Path $PSScriptRoot '_env.ps1')
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$outDir = if ([System.IO.Path]::IsPathRooted($OutputDir)) { $OutputDir } else { Join-Path $root $OutputDir }
$apiProject = Join-Path $root 'src\GroupGame.Api\GroupGame.Api.csproj'
$webDir = Join-Path $root 'apps\admin-web'
$apiOut = Join-Path $outDir 'api'
$webOut = Join-Path $outDir 'web'

function Write-Step([string]$Message) { Write-Output "==> $Message" }

# --- Валидация входных данных -------------------------------------------------------------
$parsed = $null
if (-not [uri]::TryCreate($ApiBaseUrl, [System.UriKind]::Absolute, [ref]$parsed) -or $parsed.Scheme -ne 'https') {
    throw 'ApiBaseUrl должен быть абсолютным HTTPS-адресом, например https://api.groupgame.example'
}
if ($parsed.Host -in @('127.0.0.1', 'localhost') -or $parsed.IsLoopback) {
    Write-Output 'ВНИМАНИЕ: ApiBaseUrl указывает на localhost — это допустимо только для проверки, не для публикации.'
}
$ApiBaseUrl = $ApiBaseUrl.TrimEnd('/')
if ($Runtime -and $Runtime -notmatch '^(linux|win|osx)-(x64|arm64|arm|x86)$') {
    throw "Неизвестный RID: $Runtime. Ожидается, например, linux-x64 или linux-arm64."
}
if ($SelfContained -and -not $Runtime) {
    throw 'Для self-contained публикации укажите -Runtime (по умолчанию linux-x64).'
}
if ($Runtime) {
    Write-Output "Цель публикации: $Runtime, $(if ($SelfContained) { 'self-contained' } else { 'framework-dependent' })$(if ($ReadyToRun) { ', ReadyToRun' } else { '' })."
}

# --- Остановка запущенного API (publish пишет в bin/ и не сможет перезаписать залоченные dll) ---
$runningApi = Get-Process -Name GroupGame.Api -ErrorAction SilentlyContinue
if ($runningApi) {
    if (-not $ForceStopApi) {
        throw 'API сейчас запущен и блокирует файлы сборки. Остановите его или повторите с -ForceStopApi.'
    }
    $runningApi | Stop-Process -Force
    Start-Sleep -Seconds 2
    Write-Step 'Запущенный API остановлен (-ForceStopApi).'
}

New-Item -ItemType Directory -Force -Path $outDir | Out-Null
if (Test-Path $apiOut) { Remove-Item $apiOut -Recurse -Force }

# --- Backend: dotnet publish -c Release ----------------------------------------------------
Write-Step 'Публикую backend (Release) ...'
$publishArgs = @('publish', $apiProject, '-c', 'Release', '--nologo', '-o', $apiOut,
    '-p:UseSharedCompilation=false', '-p:ServerGarbageCollection=true', '-p:PublishTrimmed=false')
if ($Runtime) { $publishArgs += @('-r', $Runtime) }
$publishArgs += $(if ($SelfContained) { '--self-contained' } else { '--no-self-contained' })
if ($ReadyToRun) { $publishArgs += @('-p:PublishReadyToRun=true') }

& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish завершился с ошибкой.' }

$apiDll = Join-Path $apiOut 'GroupGame.Api.dll'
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

# --- Проверка production-конфигурации ----------------------------------------------------
Write-Step 'Проверяю production-конфигурацию ...'
$productionConfig = Join-Path $apiOut 'appsettings.Production.json'
if (-not (Test-Path $productionConfig)) { throw 'В публикации отсутствует appsettings.Production.json' }
$config = Get-Content $productionConfig -Raw | ConvertFrom-Json
$provider = $config.Payments.Provider
if ($provider -eq 'Simulated') {
    throw "appsettings.Production.json: Payments:Provider=$provider; симулятор в Production запрещён. " +
          "Ожидается внешний реальный провайдер или временный Disabled (провайдер ещё не выбран)."
}
if ($config.Database.AutoMigrate -eq $true) {
    throw 'appsettings.Production.json: Database:AutoMigrate=true, для Production ожидается false (миграции вручную).'
}
if ($config.Jwt.SigningKey) {
    throw 'appsettings.Production.json не должен содержать Jwt:SigningKey — ключ задаётся только через окружение.'
}
if ($provider -eq 'Disabled') {
    Write-Step 'Production-конфигурация: Payments=Disabled — внешний провайдер ещё не выбран (временно, ручная активация админом); AutoMigrate=false; секреты не встроены.'
}
else {
    Write-Step "Production-конфигурация: внешний провайдер Payments=$provider; AutoMigrate=false; секреты не встроены."
}

# --- Web: vite build с production API URL --------------------------------------------------
if (-not $SkipWeb) {
    if (Test-Path $webOut) { Remove-Item $webOut -Recurse -Force }
    Write-Step "Собираю admin-web (VITE_API_BASE_URL=$ApiBaseUrl) ..."
    if (-not (Test-Path (Join-Path $webDir 'node_modules'))) {
        Write-Step 'node_modules отсутствует — выполняю npm ci ...'
        Push-Location $webDir
        try {
            & npm ci
            if ($LASTEXITCODE -ne 0) { throw 'npm ci завершился с ошибкой.' }
        }
        finally { Pop-Location }
    }

    $env:VITE_API_BASE_URL = $ApiBaseUrl
    Push-Location $webDir
    try {
        & npm run build
        if ($LASTEXITCODE -ne 0) { throw 'npm run build (admin-web) завершился с ошибкой.' }
    }
    finally { Pop-Location; Remove-Item Env:VITE_API_BASE_URL -ErrorAction SilentlyContinue }

    $dist = Join-Path $webDir 'dist'
    if (-not (Test-Path (Join-Path $dist 'index.html'))) { throw 'Сборка web не создала dist\index.html' }
    New-Item -ItemType Directory -Force -Path $webOut | Out-Null
    Copy-Item (Join-Path $dist '*') $webOut -Recurse -Force
    Write-Step "Веб-артефакты скопированы в $webOut"
}
else {
    Write-Step 'Сборка web пропущена (-SkipWeb).'
}

# --- Итог и чек-лист ----------------------------------------------------------------------
Write-Output ''
Write-Output 'Готово. Production-артефакты:'
Write-Output "  API: $apiOut"
if (-not $SkipWeb) { Write-Output "  Web: $webOut" }
Write-Output ''
Write-Output 'Перед публикацией (подробно — docs/DEPLOYMENT.md):'
Write-Output '  1. PostgreSQL: создайте БД GroupeGameBase и примените миграции.'
Write-Output '     Для сервера без .NET SDK удобнее bundle, собранный под Linux:'
Write-Output '       dotnet ef migrations bundle -p src/GroupGame.Infrastructure -s src/GroupGame.Api --configuration Release `'
Write-Output '           -r linux-x64 --self-contained -o artifacts/production/efbundle'
Write-Output '  2. Переменные окружения на сервере (обязательные):'
Write-Output '     ASPNETCORE_ENVIRONMENT=Production'
Write-Output '     ConnectionStrings__Default=<PostgreSQL GroupeGameBase>'
Write-Output '     Jwt__SigningKey=<случайный секрет не короче 32 символов>'
Write-Output '     Seed__AdminEmail=<email первого администратора>'
Write-Output '     Seed__AdminPassword=<надёжный пароль>'
Write-Output '     Cors__AllowedOrigins__0=https://<домен веб-приложения>'
Write-Output '  3. HTTPS: публичный сертификат (Kestrel Certificates:Default:Path/Password или reverse-proxy с TLS).'
Write-Output '  4. Web: раздавайте папку web статикой с SPA-fallback на index.html и HTTPS.'
Write-Output '  5. Проверьте: /health/ready=200, вход админа, каталог; пока внешний провайдер не подключён — checkout Premium → 503 PAYMENT_UNAVAILABLE и ручная активация админом (после подключения провайдера — оплата через него).'
Write-Output "  6. Запуск на VPS: $(if ($SelfContained) { 'копируйте папку и запускайте ./GroupGame.Api (runtime не нужен);' } else { 'установите aspnetcore-runtime-10.0 и запускайте dotnet GroupGame.Api.dll;' })"
Write-Output '     systemd/nginx-пример — docs/DEPLOYMENT.md §3.3–3.4.'
Write-Output '  7. APK/AAB для сторов — только вручную: scripts\build-apk.ps1 -Production -KeystorePath ... -Format aab'
