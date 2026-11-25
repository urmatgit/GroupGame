# Starts (and initialises on first run) a local PostgreSQL cluster for development and tests.
# Uses the PostgreSQL 14 binaries already installed on this machine, so no Docker is required.
#
# Note: on this machine pg_ctl.exe aborts with "error 87" because of the console code page, so the
# server is started/stopped directly through postgres.exe and the postmaster PID file.
param(
    [int]$Port = 55432,
    [switch]$Stop,
    [switch]$Reset
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$pgBin = 'C:\Program Files\PostgreSQL\14\bin'
$dataDir = Join-Path $root '.local\pgdata'
$logFile = Join-Path $root '.local\pg.log'
$errFile = Join-Path $root '.local\pg.err.log'
$pidFile = Join-Path $dataDir 'postmaster.pid'

if (-not (Test-Path (Join-Path $pgBin 'postgres.exe'))) { throw "PostgreSQL binaries not found in $pgBin" }

function Test-Port([int]$p) {
    try { $c = New-Object System.Net.Sockets.TcpClient; $c.Connect('127.0.0.1', $p); $c.Close(); return $true } catch { return $false }
}

function Stop-Cluster {
    if (Test-Path $pidFile) {
        $pidValue = (Get-Content $pidFile -TotalCount 1).Trim()
        if ($pidValue -match '^\d+$') {
            # Graceful first: SIGTERM equivalent for postgres on Windows is a fast shutdown request.
            & (Join-Path $pgBin 'pg_ctl.exe') -D $dataDir stop -m fast 2>&1 | Out-Null
            Start-Sleep -Seconds 2
            if (Get-Process -Id ([int]$pidValue) -ErrorAction SilentlyContinue) {
                Stop-Process -Id ([int]$pidValue) -Force -ErrorAction SilentlyContinue
            }
        }
        Remove-Item $pidFile -Force -ErrorAction SilentlyContinue
    }
}

if ($Stop) { Stop-Cluster; Write-Output 'postgres stopped'; return }

if ($Reset) {
    Stop-Cluster
    if (Test-Path $dataDir) { Remove-Item $dataDir -Recurse -Force }
}

if (-not (Test-Path (Join-Path $dataDir 'PG_VERSION'))) {
    Write-Output "Initialising cluster in $dataDir ..."
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dataDir) | Out-Null
    # initdb also reports the harmless console-codepage "error 87"; PG_VERSION is the real signal.
    & (Join-Path $pgBin 'initdb.exe') -D $dataDir -U postgres -E UTF8 --locale=C -A trust 2>&1 | Out-Null
    if (-not (Test-Path (Join-Path $dataDir 'PG_VERSION'))) { throw "initdb failed: $dataDir\PG_VERSION was not created" }
    Add-Content -Path (Join-Path $dataDir 'postgresql.conf') -Value @"
port = $Port
listen_addresses = '127.0.0.1'
max_connections = 200
log_timezone = 'UTC'
timezone = 'UTC'
"@
}

if (-not (Test-Port $Port)) {
    Write-Output "Starting PostgreSQL on port $Port ..."
    # The server must not inherit the harness sandbox handles or the console pipe of this script,
    # so it is created through WMI as a fully detached process (no handle inheritance).
    $cmdLine = '"{0}" -D "{1}" -p {2} -c listen_addresses=127.0.0.1' -f (Join-Path $pgBin 'postgres.exe'), $dataDir, $Port
    $created = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $cmdLine; CurrentDirectory = $root }
    if ($created.ReturnValue -ne 0) { throw "Could not start postgres.exe (Win32_Process.Create returned $($created.ReturnValue))" }
    for ($i = 0; $i -lt 60; $i++) { if (Test-Port $Port) { break }; Start-Sleep -Milliseconds 500 }
}

if (-not (Test-Port $Port)) {
    Get-Content $errFile -Tail 20 -ErrorAction SilentlyContinue
    throw "PostgreSQL did not start on port $Port"
}

$psql = Join-Path $pgBin 'psql.exe'
$env:PGPASSWORD = 'postgres'
$env:PGCLIENTENCODING = 'UTF8'
foreach ($db in @('groupgame_dev', 'groupgame_test')) {
    $exists = & $psql -h 127.0.0.1 -p $Port -U postgres -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname='$db'" 2>&1
    if ("$exists".Trim() -ne '1') {
        & $psql -h 127.0.0.1 -p $Port -U postgres -d postgres -c "CREATE DATABASE $db" 2>&1 | Out-Null
        Write-Output "created database $db"
    }
    else { Write-Output "database $db ready" }
}

Write-Output "PostgreSQL ready at Host=127.0.0.1;Port=$Port;Username=postgres;Password=postgres"
