# Копия рабочей БД GroupeGameBase → тестовую GroupeGameBaseTest (dump + restore).
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-sync.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-sync.ps1 -KeepDump
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-sync.ps1 -InstallTask   # ежедневно 04:00
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-sync.ps1 -UninstallTask
#
# ВНИМАНИЕ: целевая БД ПЕРЕСОЗДАЁТСЯ (DROP/CREATE) и полностью заменяется данными источника.
# Разрешены только имена тестовых БД (содержат «Test»); Production-БД как цель запрещена.
# Если с тестовой БД работает локальный Development-API — он переподключится сам;
# при необходимости перезапустите `scripts\run-api.ps1 -Mode Development`.
param(
    [string]$SourceDatabase = 'GroupeGameBase',
    [string]$TargetDatabase = 'GroupeGameBaseTest',
    [string]$PgBin = '',
    [string]$OutputDir = '.local\backups',
    [switch]$KeepDump,
    [switch]$InstallTask,
    [switch]$UninstallTask,
    [string]$TaskName = 'GroupGame-DB-Sync',
    [string]$Time = '04:00'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_env.ps1')
. (Join-Path $PSScriptRoot 'db-common.ps1')

$root = Split-Path -Parent $PSScriptRoot

if ($UninstallTask) {
    Unregister-GroupGameTask -TaskName $TaskName
    return
}

if ($SourceDatabase -eq $TargetDatabase) { throw 'Источник и цель совпадают.' }
if ($SourceDatabase -notmatch '^[A-Za-z0-9_]+$' -or $TargetDatabase -notmatch '^[A-Za-z0-9_]+$') {
    throw 'Имена баз должны содержать только латиницу, цифры и _.'
}
if ($TargetDatabase -notmatch 'Test') {
    throw "Целевая база должна быть тестовой (содержать «Test»), получено: $TargetDatabase. Production-базу перезаписывать нельзя."
}
if ($SourceDatabase -match 'Test') {
    Write-Output "ВНИМАНИЕ: источник «$SourceDatabase» похож на тестовую базу."
}

$PgBin = Resolve-PgBin $PgBin
$outDir = if ([System.IO.Path]::IsPathRooted($OutputDir)) { $OutputDir } else { Join-Path $root $OutputDir }
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$logFile = Join-Path $outDir 'sync.log'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$dumpFile = Join-Path $outDir "sync-$SourceDatabase-to-$TargetDatabase-$stamp.dump"

$source = Get-PgConnection -Database $SourceDatabase
$target = Get-PgConnection -Database $TargetDatabase

Write-BackupLog $logFile "=== Синхронизация $SourceDatabase -> $TargetDatabase ==="

# 1. Считаем контрольные значения источника.
$sourceUsers = [int](Invoke-Psql $source $SourceDatabase 'SELECT count(*) FROM "Users"' -PgBin $PgBin)
$sourceMigrations = [int](Invoke-Psql $source $SourceDatabase 'SELECT count(*) FROM "__EFMigrationsHistory"' -PgBin $PgBin)
Write-BackupLog $logFile "Источник: Users=$sourceUsers, migrations=$sourceMigrations"

# 2. Дамп источника.
Write-BackupLog $logFile "pg_dump: $SourceDatabase -> $dumpFile"
Invoke-WithPgPassword $source {
    & (Join-Path $PgBin 'pg_dump.exe') `
        -h $source.Host -p $source.Port -U $source.Username -d $SourceDatabase `
        -Fc --no-owner --no-privileges -f $dumpFile 2>&1 | ForEach-Object { $_.Trim() }
}
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $dumpFile)) { throw 'pg_dump завершился с ошибкой.' }
Write-BackupLog $logFile "Дамп готов: $([math]::Round((Get-Item $dumpFile).Length / 1MB, 2)) МБ"

# 3. Пересоздаём целевую БД (только тестовую).
Write-BackupLog $logFile "Пересоздаю $TargetDatabase ..."
Invoke-Psql -Connection $target -Database 'postgres' -PgBin $PgBin -Sql ("SELECT pg_terminate_backend(pid) FROM pg_stat_activity " +
    "WHERE datname = '$TargetDatabase' AND pid <> pg_backend_pid()") | Out-Null
Invoke-Psql -Connection $target -Database 'postgres' -PgBin $PgBin -Sql "DROP DATABASE IF EXISTS `"$TargetDatabase`"" | Out-Null
Invoke-Psql -Connection $target -Database 'postgres' -PgBin $PgBin -Sql "CREATE DATABASE `"$TargetDatabase`"" | Out-Null

# 4. Восстанавливаем дамп.
Write-BackupLog $logFile "pg_restore -> $TargetDatabase ..."
Invoke-WithPgPassword $target {
    & (Join-Path $PgBin 'pg_restore.exe') `
        -h $target.Host -p $target.Port -U $target.Username -d $TargetDatabase `
        --no-owner --no-privileges --exit-on-error $dumpFile 2>&1 | ForEach-Object { $_.Trim() }
}
if ($LASTEXITCODE -ne 0) { throw 'pg_restore завершился с ошибкой.' }

# 5. Проверка полноты.
$targetUsers = [int](Invoke-Psql $target $TargetDatabase 'SELECT count(*) FROM "Users"' -PgBin $PgBin)
$targetMigrations = [int](Invoke-Psql $target $TargetDatabase 'SELECT count(*) FROM "__EFMigrationsHistory"' -PgBin $PgBin)
Write-BackupLog $logFile "Цель: Users=$targetUsers, migrations=$targetMigrations"
if ($targetUsers -ne $sourceUsers) { throw "Несовпадение Users: источник $sourceUsers, цель $targetUsers" }
if ($targetMigrations -ne $sourceMigrations) { throw "Несовпадение migrations: источник $sourceMigrations, цель $targetMigrations" }

if (-not $KeepDump) {
    Remove-Item $dumpFile -Force -ErrorAction SilentlyContinue
    Write-BackupLog $logFile 'Промежуточный дамп удалён ( -KeepDump сохраняет ).'
}
else {
    Write-BackupLog $logFile "Промежуточный дамп сохранён: $dumpFile"
}
Write-BackupLog $logFile "OK: $SourceDatabase -> $TargetDatabase синхронизированы (Users=$targetUsers)."
Write-Output 'Если с тестовой БД работал Development-API и запросы временно падают — перезапустите его:'
Write-Output '  powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Development'

if ($InstallTask) {
    $args = "-SourceDatabase $SourceDatabase -TargetDatabase $TargetDatabase"
    Register-GroupGameDailyTask -TaskName $TaskName -Time $Time `
        -ScriptPath (Join-Path $PSScriptRoot 'db-sync.ps1') -Arguments $args `
        -Description 'Ежедневная копия GroupeGameBase -> GroupeGameBaseTest'
}
