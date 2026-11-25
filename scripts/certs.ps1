# Генерирует локальный dev-сертификат для HTTPS-only окружения:
#   .local/certs/groupgame-dev.pfx   — для Kestrel (API) и Vite (dev-сервер)
#   .local/certs/password.txt        — пароль PFX для launch-скриптов (git-ignored)
#
# Запуск:  powershell -NoProfile -ExecutionPolicy Bypass -File scripts\certs.ps1
#          powershell -NoProfile -ExecutionPolicy Bypass -File scripts\certs.ps1 -Force
#          powershell -NoProfile -ExecutionPolicy Bypass -File scripts\certs.ps1 -NoTrust
param(
    [string]$Password = 'GroupGameDev1!',
    [switch]$Force,
    [switch]$NoTrust
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_env.ps1')

$root = Split-Path -Parent $PSScriptRoot
$certDir = Join-Path $root '.local\certs'
$pfxPath = Join-Path $certDir 'groupgame-dev.pfx'
$passwordPath = Join-Path $certDir 'password.txt'

New-Item -ItemType Directory -Force -Path $certDir | Out-Null

function Test-Certificate([string]$path) {
    if (-not (Test-Path $path)) { return $false }
    try {
        $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($path, $Password)
        # Перегенерируем, если сертификат истекает в ближайшие 30 дней.
        return $cert.NotAfter -gt (Get-Date).AddDays(30)
    } catch {
        return $false
    }
}

if ($Force -or -not (Test-Certificate $pfxPath)) {
    Write-Output 'Генерируем dev-сертификат через dotnet dev-certs ...'
    & dotnet dev-certs https -ep $pfxPath -p $Password
    if ($LASTEXITCODE -ne 0) { throw 'dotnet dev-certs https завершился с ошибкой. Установлен ли .NET SDK?' }
    if (-not (Test-Path $pfxPath)) { throw "Не удалось создать $pfxPath" }
} else {
    Write-Output "Используем существующий сертификат: $pfxPath"
}

Set-Content -Path $passwordPath -Value $Password -Encoding ASCII

$certificate = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($pfxPath, $Password)
Write-Output "PFX:        $pfxPath"
Write-Output "Subject:    $($certificate.Subject)"
Write-Output "Действует:  $($certificate.NotBefore.ToString('yyyy-MM-dd')) — $($certificate.NotAfter.ToString('yyyy-MM-dd'))"

if (-not $NoTrust) {
    Write-Output 'Пытаемся добавить сертификат в доверенные (может потребоваться подтверждение UAC) ...'
    try {
        & dotnet dev-certs https --trust
        if ($LASTEXITCODE -eq 0) {
            Write-Output 'OK: сертификат добавлен в доверенные для текущего пользователя.'
        } else {
            Write-Output 'ПРЕДУПРЕЖДЕНИЕ: не удалось добавить сертификат в доверенные автоматически.'
        }
    } catch {
        Write-Output "ПРЕДУПРЕЖДЕНИЕ: --trust недоступен: $($_.Exception.Message)"
    }
    Write-Output ''
    Write-Output 'Если браузер всё ещё предупреждает о сертификате, импортируйте PFX вручную (Windows):'
    Write-Output "  $pfxPath -> «Доверенные корневые центры сертификации» (пароль в $passwordPath)"
}
