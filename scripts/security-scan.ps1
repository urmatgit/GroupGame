# Secret, dependency and upload guard for local/CI runs.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File scripts\security-scan.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$patterns = @(
    'ghp_[A-Za-z0-9]{30,}',
    'github_pat_[A-Za-z0-9_]{20,}',
    'AKIA[0-9A-Z]{16}',
    '-----BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY-----',
    'development-billing-webhook-secret-change-me',
    'Password=IamAdmin1'
)

# This test intentionally signs a request with the historically published default
# webhook secret to prove that it is now rejected.
$allowedFiles = @(
    'tests/GroupGame.IntegrationTests/Auth/SubscriptionsTests.cs',
    'scripts/security-scan.ps1'
)

$files = & git -c core.quotepath=false ls-files
$findings = @()
foreach ($file in $files) {
    if ($allowedFiles -contains $file) { continue }
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { continue }
    $matches = Select-String -LiteralPath $file -Pattern $patterns -AllMatches -ErrorAction SilentlyContinue
    foreach ($match in $matches) {
        foreach ($hit in $match.Matches) {
            $findings += "$file`:$($match.LineNumber): $($hit.Value)"
        }
    }
}

if ($findings.Count -gt 0) {
    Write-Host 'Potential secrets found in tracked files:' -ForegroundColor Red
    $findings | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host 'Secret scan: OK'

if (Get-Command dotnet -ErrorAction SilentlyContinue) {
    Write-Host 'Scanning NuGet dependencies for known vulnerabilities (advisory)...'
    & dotnet list GroupGame.sln package --vulnerable --include-transitive
}

foreach ($app in @('apps/admin-web', 'apps/mobile')) {
    if (-not (Test-Path (Join-Path $app 'node_modules'))) { continue }
    if (-not (Get-Command npm -ErrorAction SilentlyContinue)) { continue }
    Write-Host "Scanning npm dependencies in $app (advisory)..."
    Push-Location $app
    try {
        & npm audit --audit-level=high
    }
    finally {
        Pop-Location
    }
}

exit 0
