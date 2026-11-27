from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes()
    text = raw.decode("utf-8").replace("\r\n", "\n")
    for old, new in pairs:
        if old not in text:
            print("WARN", rel, "->", old[:60])
            continue
        text = text.replace(old, new, 1)
    p.write_bytes(("\ufeff" + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK", rel)

patch("scripts/db-common.ps1", [(
    "function Invoke-Psql([hashtable]$Connection, [string]$Database, [string]$Sql) {\n",
    "function Invoke-Psql([hashtable]$Connection, [string]$Database, [string]$Sql, [string]$PgBin = '') {\n",
), (
    "        $output = & (Join-Path $script:PgBin 'psql.exe') `\n",
    "        $output = & (Join-Path $PgBin 'psql.exe') `\n",
)])

patch("scripts/db-backup.ps1", [(
    "$script:PgBin = Resolve-PgBin $PgBin\n",
    "$PgBin = Resolve-PgBin $PgBin\n",
), (
    "        & (Join-Path $script:PgBin 'pg_dump.exe') `\n",
    "        & (Join-Path $PgBin 'pg_dump.exe') `\n",
), (
    "        & (Join-Path $script:PgBin 'pg_restore.exe') -l $file *> $null\n",
    "        & (Join-Path $PgBin 'pg_restore.exe') -l $file *> $null\n",
)])

patch("scripts/db-sync.ps1", [(
    "$script:PgBin = Resolve-PgBin $PgBin\n",
    "$PgBin = Resolve-PgBin $PgBin\n",
), (
    "$sourceUsers = [int](Invoke-Psql $source $SourceDatabase 'SELECT count(*) FROM \"Users\"')\n",
    "$sourceUsers = [int](Invoke-Psql $source $SourceDatabase 'SELECT count(*) FROM \"Users\"' -PgBin $PgBin)\n",
), (
    "$sourceMigrations = [int](Invoke-Psql $source $SourceDatabase 'SELECT count(*) FROM \"__EFMigrationsHistory\"')\n",
    "$sourceMigrations = [int](Invoke-Psql $source $SourceDatabase 'SELECT count(*) FROM \"__EFMigrationsHistory\"' -PgBin $PgBin)\n",
), (
    "        & (Join-Path $script:PgBin 'pg_dump.exe') `\n",
    "        & (Join-Path $PgBin 'pg_dump.exe') `\n",
), (
    "Invoke-Psql $target 'postgres' (\"SELECT pg_terminate_backend(pid) FROM pg_stat_activity \" +\n    \"WHERE datname = '$TargetDatabase' AND pid <> pg_backend_pid()\") | Out-Null\n",
    "Invoke-Psql -Connection $target -Database 'postgres' -PgBin $PgBin -Sql (\"SELECT pg_terminate_backend(pid) FROM pg_stat_activity \" +\n    \"WHERE datname = '$TargetDatabase' AND pid <> pg_backend_pid()\") | Out-Null\n",
), (
    "Invoke-Psql $target 'postgres' \"DROP DATABASE IF EXISTS `\"$TargetDatabase`\"\" | Out-Null\n",
    "Invoke-Psql -Connection $target -Database 'postgres' -PgBin $PgBin -Sql \"DROP DATABASE IF EXISTS `\"$TargetDatabase`\"\" | Out-Null\n",
), (
    "Invoke-Psql $target 'postgres' \"CREATE DATABASE `\"$TargetDatabase`\"\" | Out-Null\n",
    "Invoke-Psql -Connection $target -Database 'postgres' -PgBin $PgBin -Sql \"CREATE DATABASE `\"$TargetDatabase`\"\" | Out-Null\n",
), (
    "        & (Join-Path $script:PgBin 'pg_restore.exe') `\n",
    "        & (Join-Path $PgBin 'pg_restore.exe') `\n",
), (
    "$targetUsers = [int](Invoke-Psql $target $TargetDatabase 'SELECT count(*) FROM \"Users\"')\n",
    "$targetUsers = [int](Invoke-Psql $target $TargetDatabase 'SELECT count(*) FROM \"Users\"' -PgBin $PgBin)\n",
), (
    "$targetMigrations = [int](Invoke-Psql $target $TargetDatabase 'SELECT count(*) FROM \"__EFMigrationsHistory\"')\n",
    "$targetMigrations = [int](Invoke-Psql $target $TargetDatabase 'SELECT count(*) FROM \"__EFMigrationsHistory\"' -PgBin $PgBin)\n",
)])
print("done")