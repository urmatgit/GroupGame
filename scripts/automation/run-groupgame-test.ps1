$ErrorActionPreference = 'Continue'

$scriptDir = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent $scriptDir)
Set-Location $root

$logDir = Join-Path $root '.local\automation\logs'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$logFile = Join-Path $logDir ('task-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.log')

function Write-RunLog([string]$text) {
    $line = '[' + (Get-Date -Format 'yyyy-MM-ddTHH:mm:ss') + '] ' + $text
    Write-Output $line
    Add-Content -Path $logFile -Value $line -Encoding UTF8
}

$node = (Get-Command node -ErrorAction SilentlyContinue)
if (-not $node) {
    Write-RunLog 'node.exe not found in PATH; task skipped.'
    exit 1
}

$configPath = Join-Path $root '.local\automation\config.json'
if (-not (Test-Path $configPath)) {
    Write-RunLog ("Config not found: " + $configPath + "; task skipped.")
    exit 1
}

$runner = Join-Path $root 'scripts\automation\groupgame-test.mjs'
Write-RunLog ("Start: " + $node.Source + " " + $runner)

& $node.Source $runner 2>&1 | ForEach-Object {
    Write-Output $_
    Add-Content -Path $logFile -Value $_ -Encoding UTF8
}

$code = $LASTEXITCODE
Write-RunLog ('Exit code: ' + $code)

# Keep the local automation logs small.
Get-ChildItem -Path $logDir -Filter '*.log' |
    Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-14) } |
    Remove-Item -Force -ErrorAction SilentlyContinue

exit $code
