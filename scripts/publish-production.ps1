# Готовит production-артефакты backend и веб-приложения для публикации.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish-production.ps1 `
#       -ApiBaseUrl https://api.groupgame.example
#
# Что делает:
#   1. Собирает backend в Release и публикует его в artifacts\production\api
#      (framework-dependent по умолчанию; -Runtime win-x64 -SelfContained — self-contained).
#   2. Проверяет, что опубликованный appsettings.Production.json соответствует рабочему режиму
#      (Payments:Provider=Disabled, пустой Jwt:SigningKey, AutoMigrate=false).
#   3. Собирает admin-web с VITE_API_BASE_URL=<ApiBaseUrl> и копирует dist в artifacts\production\web.
#   4. Печатает чек-лист публикации (секреты окружения, миграции, HTTPS, seed администратора).
#
# Тесты в публикацию не входят: перед релизом прогоните scripts\test.ps1 (unit + integration).
# APK/AAB собирается отдельно и только вручную (scripts\build-apk.ps1 -Production ...).
param(
    [Parameter(Mandatory = $true)]
    [string]$ApiBaseUrl,
    [string]$OutputDir = 'artifacts\production',
    [string]$Runtime = '',
    [switch]$SelfContained,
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
if ($Runtime -and -not $SelfContained) {
    Write-Output 'ВНИМАНИЕ: указан -Runtime без -SelfContained — публикация будет framework-dependent под выбранный RID.'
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
if (Test-Path $webOut) { Remove-Item $webOut -Recurse -Force }

# --- Backend: dotnet publish -c Release ----------------------------------------------------
Write-Step 'Публикую backend (Release) ...'
$publishArgs = @('publish', $apiProject, '-c', 'Release', '--nologo', '-o', $apiOut,
    '-p:UseSharedCompilation=false')
if ($Runtime) { $publishArgs += @('-r', $Runtime) }
$publishArgs += $(if ($SelfContained) { '--self-contained' } else { '--no-self-contained' })

& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish завершился с ошибкой.' }

$apiDll = Join-Path $apiOut 'GroupGame.Api.dll'
if (-not (Test-Path $apiDll)) { throw "В $apiOut нет GroupGame.Api.dll" }

# --- Проверка production-конфигурации ----------------------------------------------------
Write-Step 'Проверяю production-конфигурацию ...'
$productionConfig = Join-Path $apiOut 'appsettings.Production.json'
if (-not (Test-Path $productionConfig)) { throw 'В публикации отсутствует appsettings.Production.json' }
$config = Get-Content $productionConfig -Raw | ConvertFrom-Json
$provider = $config.Payments.Provider
if ($provider -ne 'Disabled') {
    throw "appsettings.Production.json: Payments:Provider=$provider, ожидается Disabled (симулятор оплаты в Production запрещён)."
}
if ($config.Database.AutoMigrate -eq $true) {
    throw 'appsettings.Production.json: Database:AutoMigrate=true, для Production ожидается false (миграции вручную).'
}
if ($config.Jwt.SigningKey) {
    throw 'appsettings.Production.json не должен содержать Jwt:SigningKey — ключ задаётся только через окружение.'
}
Write-Step 'Production-конфигурация в порядке: Payments=Disabled, AutoMigrate=false, секреты не встроены.'

# --- Web: vite build с production API URL --------------------------------------------------
if (-not $SkipWeb) {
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
Write-Output '  1. PostgreSQL: создайте БД GroupeGameBase и выполните миграции:'
Write-Output '     $env:ConnectionStrings__Default="Host=...;Database=GroupeGameBase;Username=...;Password=..."'
Write-Output '     dotnet ef database update -p src/GroupGame.Infrastructure -s src/GroupGame.Api --no-build -c Release'
Write-Output '  2. Переменные окружения на сервере (обязательные):'
Write-Output '     ASPNETCORE_ENVIRONMENT=Production'
Write-Output '     ConnectionStrings__Default=<PostgreSQL GroupeGameBase>'
Write-Output '     Jwt__SigningKey=<случайный секрет не короче 32 символов>'
Write-Output '     Seed__AdminEmail=<email первого администратора>'
Write-Output '     Seed__AdminPassword=<надёжный пароль>'
Write-Output '     Cors__AllowedOrigins__0=https://<домен веб-приложения>'
Write-Output '  3. HTTPS: публичный сертификат (Kestrel Certificates:Default:Path/Password или reverse-proxy с TLS).'
Write-Output '  4. Web: раздавайте папку web статикой с SPA-fallback на index.html и HTTPS.'
Write-Output '  5. Проверьте: /health/ready=200, вход админа, каталог, checkout → 503 PAYMENT_UNAVAILABLE (симулятор в Production запрещён).'
Write-Output '  6. APK/AAB для сторов — только вручную: scripts\build-apk.ps1 -Production -KeystorePath ... -Format aab'
