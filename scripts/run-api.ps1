# Запускает API Group Game в одном из трёх режимов: Development / Test / Production.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Development
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Test
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Production -Migrate
#
# Режимы (см. appsettings.<Mode>.json):
#   Development — БД GroupeGameBaseTest, демо-данные, симулятор оплаты включён;
#   Test        — БД GroupeGameBaseTest, демо-данные, симулятор оплаты включён (для приёмочных прогонов);
#   Production  — БД GroupeGameBase, демо-данные не создаются, оплата через внешний реальный
#                 провайдер (симулятор ЗАПРЕЩЁН); пока провайдер не выбран — Payments:Provider=Disabled:
#                 checkout 503, подписку активирует администратор; миграции только с -Migrate.
#
# Production-секреты берутся из переменных окружения (ConnectionStrings__Default, Jwt__SigningKey,
# Seed__AdminEmail/Seed__AdminPassword). Для локальной проверки допускается fallback на локальные
# dev-креды — скрипт предупредит об этом.
param(
    [ValidateSet('Development', 'Test', 'Production')]
    [string]$Mode = 'Development',
    [int]$Port = 5443,
    [switch]$NoBuild,
    [switch]$Migrate
)
. (Join-Path $PSScriptRoot '_env.ps1')
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$apiDir = Join-Path $root 'src\GroupGame.Api'
$psql = 'C:\Program Files\PostgreSQL\14\bin\psql.exe'

function Read-ModeSettings([string]$mode) {
    $base = Get-Content (Join-Path $apiDir 'appsettings.json') -Raw | ConvertFrom-Json
    $modeFile = Join-Path $apiDir "appsettings.$mode.json"
    if (Test-Path $modeFile) {
        $overrides = Get-Content $modeFile -Raw | ConvertFrom-Json
        # Небольшой merge одного уровня вложенности, достаточный для ConnectionStrings/Payments/Database.
        foreach ($property in $overrides.PSObject.Properties) {
            if ($property.Value -is [System.Management.Automation.PSCustomObject]) {
                $target = $base.($property.Name)
                if ($null -eq $target) {
                    $base | Add-Member -NotePropertyName $property.Name -NotePropertyValue $property.Value -Force
                }
                else {
                    foreach ($child in $property.Value.PSObject.Properties) {
                        $target | Add-Member -NotePropertyName $child.Name -NotePropertyValue $child.Value -Force
                    }
                }
            }
            else {
                $base | Add-Member -NotePropertyName $property.Name -NotePropertyValue $property.Value -Force
            }
        }
    }
    return $base
}

function Get-ConnectionParts([string]$connectionString) {
    $parts = @{}
    foreach ($segment in $connectionString.Split(';', [System.StringSplitOptions]::RemoveEmptyEntries)) {
        $pair = $segment.Split('=', 2)
        if ($pair.Length -eq 2) { $parts[$pair[0].Trim()] = $pair[1].Trim() }
    }
    return $parts
}

function Ensure-Database([string]$connectionString) {
    if (-not (Test-Path $psql)) {
        Write-Output "psql не найден ($psql) — пропускаю автопроверку БД."
        return
    }
    $parts = Get-ConnectionParts $connectionString
    $dbName = $parts['Database']
    if ([string]::IsNullOrWhiteSpace($dbName)) { return }
    $hostName = if ($parts['Host']) { $parts['Host'] } else { '127.0.0.1' }
    $portValue = if ($parts['Port']) { $parts['Port'] } else { '5432' }
    $userName = if ($parts['Username']) { $parts['Username'] } else { 'postgres' }
    $password = $parts['Password']

    $previous = $env:PGPASSWORD
    if ($password) { $env:PGPASSWORD = $password }
    try {
        $exists = & $psql -h $hostName -p $portValue -U $userName -d postgres -tAc `
            "SELECT 1 FROM pg_database WHERE datname = '$dbName'" 2>$null
        if ($exists -ne '1') {
            Write-Output "Создаю базу данных $dbName ..."
            & $psql -h $hostName -p $portValue -U $userName -d postgres -c `
                "CREATE DATABASE ""$dbName""" 2>&1 | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "Не удалось создать базу $dbName." }
        }
    }
    finally {
        if ($null -eq $previous) { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }
        else { $env:PGPASSWORD = $previous }
    }
}

$settings = Read-ModeSettings $Mode
$connectionString = $settings.ConnectionStrings.Default
$paymentProvider = $settings.Payments.Provider
$dbName = (Get-ConnectionParts $connectionString)['Database']

if ($Mode -eq 'Production') {
    if ($env:GROUPGAME_PROD_CONNECTION) {
        $connectionString = $env:GROUPGAME_PROD_CONNECTION
        $settings.ConnectionStrings.Default = $connectionString
        $dbName = (Get-ConnectionParts $connectionString)['Database']
    }
    else {
        $local = Get-ConnectionParts $env:GROUPGAME_DEV_CONNECTION
        $connectionString = "Host=$($local['Host']);Port=$($local['Port']);Database=GroupeGameBase;" +
            "Username=$($local['Username']);Password=$($local['Password']);Application Name=GroupGame.Production"
        $settings.ConnectionStrings.Default = $connectionString
        $dbName = 'GroupeGameBase'
        Write-Output 'ВНИМАНИЕ: Production запускается с локальными кредами (GROUPGAME_PROD_CONNECTION не задан).'
        Write-Output '         Для реального продакшена задайте ConnectionStrings__Default в окружении.'
    }

    if (-not $env:Jwt__SigningKey -and -not $env:JWT__SIGNINGKEY) {
        $env:Jwt__SigningKey = 'local-production-check-signing-key-change-me-0123456789'
        Write-Output 'ВНИМАНИЕ: Jwt__SigningKey не задан — использую временный локальный ключ (только для проверки).'
    }
}

if ($Mode -ne 'Production' -and $env:GROUPGAME_DEV_CONNECTION) {
    # appsettings*.json больше не содержит пароль БД: берём локальную строку из .local/db.env
    # (её подхватывает scripts/_env.ps1) или из переменной окружения.
    $connectionString = $env:GROUPGAME_DEV_CONNECTION
    $settings.ConnectionStrings.Default = $connectionString
    $dbName = (Get-ConnectionParts $connectionString)['Database']
}

if ($Migrate) {
    $env:Database__AutoMigrate = 'true'
    $settings.Database.AutoMigrate = $true
}

Ensure-Database $connectionString
$env:ConnectionStrings__Default = $connectionString

$certPfx = Join-Path $root '.local\certs\groupgame-dev.pfx'
if (-not (Test-Path $certPfx)) {
    Write-Output 'Dev-сертификат не найден — генерируем (scripts\certs.ps1 -NoTrust) ...'
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'certs.ps1') -NoTrust
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось создать dev-сертификат.' }
}

$env:ASPNETCORE_ENVIRONMENT = $Mode
$env:DOTNET_ENVIRONMENT = $Mode
$env:ASPNETCORE_URLS = "https://127.0.0.1:$Port"
# appsettings.json фиксирует Kestrel:Endpoints:Https:Url=5443; для других портов перекрываем окружением.
$env:Kestrel__Endpoints__Https__Url = "https://127.0.0.1:$Port"
$env:Https__Port = "$Port"
$env:GROUPGAME_API_URL = "https://127.0.0.1:$Port"

$paymentInfo = if ($paymentProvider -eq 'Simulated') {
    'Simulated (демо-оплата; только Development/Test)'
} elseif ($paymentProvider -eq 'Disabled') {
    'Disabled — внешний провайдер ещё не выбран: online-оплата недоступна, подписку активирует администратор'
} else {
    "$paymentProvider (внешний провайдер)"
}
Write-Output "Режим:      $Mode"
Write-Output "База:       $dbName"
Write-Output "Оплата:     $paymentInfo"
Write-Output "Миграции:   $(if ($settings.Database.AutoMigrate) { 'применяются при старте' } else { 'выключены (запустите с -Migrate или dotnet ef database update)' })"
Write-Output "API:        https://127.0.0.1:$Port (HTTPS-only)"

if (-not $NoBuild) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'build.ps1') -Project (Join-Path $apiDir 'GroupGame.Api.csproj')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Set-Location $apiDir
& dotnet run --no-build --no-launch-profile --urls "https://127.0.0.1:$Port"
