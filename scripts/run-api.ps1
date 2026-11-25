# Starts the Group Game API over HTTPS only.
# Certificates: appsettings.json Kestrel -> Certificates:Default (CurrentUser\My, CN=localhost).
# Самостоятельный PFX в .local\certs создаётся scripts\certs.ps1 и используется Vite/Expo.
param(
    [int]$Port = 5443,
    [switch]$NoBuild
)
. (Join-Path $PSScriptRoot '_env.ps1')

$root = Split-Path -Parent $PSScriptRoot
$certPfx = Join-Path $root '.local\certs\groupgame-dev.pfx'
if (-not (Test-Path $certPfx)) {
    Write-Output 'Dev-сертификат не найден — генерируем (scripts\certs.ps1 -NoTrust) ...'
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'certs.ps1') -NoTrust
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось создать dev-сертификат.' }
}

$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = "https://127.0.0.1:$Port"
$env:GROUPGAME_API_URL = "https://127.0.0.1:$Port"

if (-not $NoBuild) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'build.ps1') -Project (Join-Path $root 'src\GroupGame.Api\GroupGame.Api.csproj')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Output "API: https://127.0.0.1:$Port (HTTPS-only)"
Set-Location (Join-Path $root 'src\GroupGame.Api')
& dotnet run --no-build --no-launch-profile --urls "https://127.0.0.1:$Port"