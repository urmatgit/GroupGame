# Ежедневный бэкап PostgreSQL (custom-format dump + проверка + ротация).
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-backup.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-backup.ps1 -Database GroupeGameBase,GroupeGameBaseTest
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-backup.ps1 -InstallTask   # ежедневно 03:00
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-backup.ps1 -UninstallTask
#
# Куда складывать: .local\backups (git-ignored) — <Database>-<timestamp>.dump (pg_dump -Fc),
# лог .local\backups\backup.log. Ротация — -RetentionDays (по умолчанию 14 дней).
# Восстановление: pg_restore -d <db> <файл> (или scripts\db-sync.ps1 для копии prod → test).
param(
    [string[]]$Database = @('GroupeGameBase'),
    [string]$OutputDir = '.local\backups',
    [int]$RetentionDays = 14,
    [string]$PgBin = '',
    [switch]$InstallTask,
    [switch]$UninstallTask,
    [string]$TaskName = 'GroupGame-DB-Backup',
    [string]$Time = '03:00'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_env.ps1')
. (Join-Path $PSScriptRoot 'db-common.ps1')

$root = Split-Path -Parent $PSScriptRoot
$databaseList = $Database | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ }
if ($databaseList.Count -eq 0) { throw 'Не указана база данных для бэкапа.' }

if ($UninstallTask) {
    Unregister-GroupGameTask -TaskName $TaskName
    return
}

$PgBin = Resolve-PgBin $PgBin
$outDir = if ([System.IO.Path]::IsPathRooted($OutputDir)) { $OutputDir } else { Join-Path $root $OutputDir }
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$logFile = Join-Path $outDir 'backup.log'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'

Write-BackupLog $logFile "=== Бэкап: $($databaseList -join ', ') ==="
$created = @()
foreach ($db in $databaseList) {
    if ($db -notmatch '^[A-Za-z0-9_]+$') { throw "Некорректное имя базы: $db" }
    $connection = Get-PgConnection -Database $db
    $file = Join-Path $outDir "$db-$stamp.dump"

    Write-BackupLog $logFile "pg_dump: $db -> $file"
    Invoke-WithPgPassword $connection {
        & (Join-Path $PgBin 'pg_dump.exe') `
            -h $connection.Host -p $connection.Port -U $connection.Username -d $db `
            -Fc --no-owner --no-privileges -f $file 2>&1 | ForEach-Object { $_.Trim() }
    }
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $file)) { throw "pg_dump для $db завершился с ошибкой." }

    # Проверка целостности дампа: pg_restore --list должен прочитать архив.
    $previous = $env:PGPASSWORD
    if ($connection.Password) { $env:PGPASSWORD = $connection.Password }
    try {
        & (Join-Path $PgBin 'pg_restore.exe') -l $file *> $null
        if ($LASTEXITCODE -ne 0) { throw "Дамп $file не читается pg_restore." }
    }
    finally {
        if ($null -eq $previous) { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }
        else { $env:PGPASSWORD = $previous }
    }

    $sizeMb = [math]::Round((Get-Item $file).Length / 1MB, 2)
    $created += $file
    Write-BackupLog $logFile "OK: $db ($sizeMb МБ) — целостность подтверждена"

    # Ротация старых дампов этой базы.
    $threshold = (Get-Date).AddDays(-$RetentionDays)
    $old = Get-ChildItem $outDir -Filter "$db-*.dump" -File -ErrorAction SilentlyContinue |
        Where-Object { $_.LastWriteTime -lt $threshold }
    foreach ($item in $old) {
        Remove-Item $item.FullName -Force
        Write-BackupLog $logFile "Ротация: удалён $($item.Name)"
    }
}

Write-BackupLog $logFile "Готово: файлов создано $($created.Count), каталог $outDir"

if ($InstallTask) {
    $args = ''
    if ($databaseList.Count -gt 0) { $args = "-Database `"$($databaseList -join ',')`"" }
    Register-GroupGameDailyTask -TaskName $TaskName -Time $Time `
        -ScriptPath (Join-Path $PSScriptRoot 'db-backup.ps1') -Arguments $args `
        -Description 'Ежедневный бэкап PostgreSQL Group Game (GroupeGameBase)'
}
