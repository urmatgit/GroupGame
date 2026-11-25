# Starts the Group Game API with the local development database.
param(
    [int]$Port = 5080,
    [switch]$NoBuild
)
. (Join-Path $PSScriptRoot '_env.ps1')

$root = Split-Path -Parent $PSScriptRoot
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = "http://127.0.0.1:$Port"
$env:DOTNET_ENVIRONMENT = 'Development'

if (-not $NoBuild) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'build.ps1') -Project (Join-Path $root 'src\GroupGame.Api\GroupGame.Api.csproj')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Set-Location (Join-Path $root 'src\GroupGame.Api')
& dotnet run --no-build --urls "http://127.0.0.1:$Port"
