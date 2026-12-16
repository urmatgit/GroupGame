# Exports the live OpenAPI contract to docs/openapi.json (for TypeScript client generation).
# Starts the API if it is not running yet, downloads /openapi/v1.json and stops what it started.
param(
    [int]$Port = 5443,
    [int]$TimeoutSeconds = 120
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_env.ps1')

$root = Split-Path -Parent $PSScriptRoot
$output = Join-Path $root 'docs\openapi.json'
$baseUrl = "https://127.0.0.1:$Port"
$startedHere = $false

function Test-Api([string]$url) {
    # PowerShell 5.1 не умеет TLS к локальному self-signed Kestrel — используем curl -k.
    $statusText = & curl.exe -k -s -o NUL -w '%{http_code}' --max-time 3 "$url/health"
    return ($statusText -eq '200')
}

if (-not (Test-Api $baseUrl)) {
    Write-Output "Starting API on $baseUrl ..."
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $process = Start-Process -FilePath 'powershell' `
        -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'run-api.ps1'), '-Port', $Port) `
        -PassThru -WindowStyle Hidden
    $startedHere = $true

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Api $baseUrl) { break }
        Start-Sleep -Seconds 2
    }
}

try {
    if (-not (Test-Api $baseUrl)) { throw "API did not become ready at $baseUrl" }
    Write-Output 'Downloading OpenAPI contract ...'
    $tempContract = [System.IO.Path]::GetTempFileName()
    & curl.exe -k -s -S -o $tempContract "$baseUrl/api/openapi/v1.json"
    $json = Get-Content -Path $tempContract -Raw -Encoding UTF8
    Remove-Item -Path $tempContract -Force -ErrorAction SilentlyContinue
    if (-not $json.TrimStart().StartsWith('{')) { throw 'Unexpected OpenAPI response' }

    # Pretty-print for readable diffs.
    $parsed = $json | ConvertFrom-Json
    $pretty = $parsed | ConvertTo-Json -Depth 100
    Set-Content -Path $output -Value $pretty -Encoding UTF8
    $size = (Get-Item $output).Length
    Write-Output "OK: $output ($size bytes)"
}
finally {
    if ($startedHere) {
        Write-Output 'Stopping the API process started by this script ...'
        Stop-Process -Name 'GroupGame.Api' -Force -ErrorAction SilentlyContinue
    }
}
