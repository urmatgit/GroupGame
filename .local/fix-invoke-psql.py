from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\scripts\db-common.ps1")
raw = p.read_bytes(); bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
old = """function Invoke-Psql([hashtable]$Connection, [string]$Database, [string]$Sql, [string]$PgBin = '') {
    $previous = $env:PGPASSWORD
    if ($Connection.Password) { $env:PGPASSWORD = $Connection.Password }
    try {
        $output = & (Join-Path $PgBin 'psql.exe') `
            -h $Connection.Host -p $Connection.Port -U $Connection.Username -d $Database `
            -v ON_ERROR_STOP=1 -tAc $Sql 2>&1
        if ($LASTEXITCODE -ne 0) { throw "psql: $output" }
        return $output
    }
    finally {
        if ($null -eq $previous) { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }
        else { $env:PGPASSWORD = $previous }
    }
}
"""
new = """function Invoke-Psql([hashtable]$Connection, [string]$Database, [string]$Sql, [string]$PgBin = '') {
    $previous = $env:PGPASSWORD
    if ($Connection.Password) { $env:PGPASSWORD = $Connection.Password }
    # SQL передаём через файл: Windows PowerShell 5.1 «съедает» двойные кавычки
    # в аргументах нативных программ, а PostgreSQL требует их для регистрозависимых имён ("Users").
    $tempFile = [System.IO.Path]::GetTempFileName()
    try {
        [System.IO.File]::WriteAllText($tempFile, $Sql, (New-Object System.Text.UTF8Encoding($false)))
        $output = & (Join-Path $PgBin 'psql.exe') `
            -h $Connection.Host -p $Connection.Port -U $Connection.Username -d $Database `
            -v ON_ERROR_STOP=1 -t -A -f $tempFile 2>&1
        if ($LASTEXITCODE -ne 0) { throw "psql: $output" }
        return $output
    }
    finally {
        Remove-Item $tempFile -Force -ErrorAction SilentlyContinue
        if ($null -eq $previous) { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }
        else { $env:PGPASSWORD = $previous }
    }
}
"""
if old in text:
    text = text.replace(old, new, 1)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
    print("OK Invoke-Psql patched")
else:
    print("WARN block not found")