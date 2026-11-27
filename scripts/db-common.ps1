# Общие функции для скриптов бэкапа/синхронизации PostgreSQL (dot-source).
# Подключается после scripts/_env.ps1.

function Resolve-PgBin([string]$PgBin = '') {
    if ($PgBin -and (Test-Path (Join-Path $PgBin 'pg_dump.exe'))) { return $PgBin }
    $candidates = @(
        'C:\Program Files\PostgreSQL\14\bin',
        'C:\Program Files\PostgreSQL\16\bin',
        'C:\Program Files\PostgreSQL\15\bin',
        'C:\Program Files\PostgreSQL\13\bin'
    )
    foreach ($candidate in $candidates) {
        if (Test-Path (Join-Path $candidate 'pg_dump.exe')) { return $candidate }
    }
    $found = Get-ChildItem 'C:\Program Files\PostgreSQL' -Directory -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending |
        ForEach-Object { Join-Path $_.FullName 'bin' } |
        Where-Object { Test-Path (Join-Path $_ 'pg_dump.exe') } |
        Select-Object -First 1
    if (-not $found) { throw 'Не найден pg_dump.exe. Укажите -PgBin (например C:\Program Files\PostgreSQL\14\bin).' }
    return $found
}

function Get-ConnectionParts([string]$connectionString) {
    $parts = @{}
    foreach ($segment in $connectionString.Split(';', [System.StringSplitOptions]::RemoveEmptyEntries)) {
        $pair = $segment.Split('=', 2)
        if ($pair.Length -eq 2) { $parts[$pair[0].Trim()] = $pair[1].Trim() }
    }
    return $parts
}

# Локальная PostgreSQL: берём host/port/user/password из окружения (prod — если задано, иначе dev),
# а имя базы подставляем нужное.
function Get-PgConnection([string]$Database) {
    $template = $env:GROUPGAME_PROD_CONNECTION
    if ([string]::IsNullOrWhiteSpace($template)) { $template = $env:GROUPGAME_DEV_CONNECTION }
    if ([string]::IsNullOrWhiteSpace($template)) {
        throw 'Не задана строка подключения (GROUPGAME_PROD_CONNECTION/GROUPGAME_DEV_CONNECTION).'
    }
    $parts = Get-ConnectionParts $template
    return @{
        Host     = if ($parts['Host']) { $parts['Host'] } else { '127.0.0.1' }
        Port     = if ($parts['Port']) { $parts['Port'] } else { '5432' }
        Username = if ($parts['Username']) { $parts['Username'] } else { 'postgres' }
        Password = $parts['Password']
        Database = $Database
    }
}

function Invoke-Psql([hashtable]$Connection, [string]$Database, [string]$Sql, [string]$PgBin = '') {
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

function Invoke-WithPgPassword([hashtable]$Connection, [scriptblock]$Action) {
    $previous = $env:PGPASSWORD
    if ($Connection.Password) { $env:PGPASSWORD = $Connection.Password }
    try { & $Action }
    finally {
        if ($null -eq $previous) { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }
        else { $env:PGPASSWORD = $previous }
    }
}

function Register-GroupGameDailyTask {
    param(
        [string]$TaskName,
        [string]$Time,
        [string]$ScriptPath,
        [string]$Arguments = '',
        [string]$Description = 'Group Game database maintenance'
    )
    $psExe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $scriptArg = "-NoProfile -ExecutionPolicy Bypass -File `"$ScriptPath`" $Arguments"
    try {
        $action = New-ScheduledTaskAction -Execute $psExe -Argument $scriptArg `
            -WorkingDirectory (Split-Path -Parent (Split-Path -Parent $ScriptPath))
        $trigger = New-ScheduledTaskTrigger -Daily -At $Time
        $settings = New-ScheduledTaskSettingsSet -StartWhenAvailable `
            -ExecutionTimeLimit (New-TimeSpan -Hours 2)
        Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger `
            -Settings $settings -Description $Description -Force | Out-Null
        Write-Output "Ежедневная задача «$TaskName» зарегистрирована на $Time (Task Scheduler)."
        return
    }
    catch {
        Write-Output "Не удалось зарегистрировать задачу через Register-ScheduledTask ($($_.Exception.Message))."
        Write-Output 'Пробую schtasks.exe (задача текущего пользователя)...'
    }

    & schtasks.exe /Create /F /SC DAILY /ST $Time /TN $TaskName `
        /TR "`"$psExe`" $scriptArg" 2>&1 | ForEach-Object { $_.Trim() }
    if ($LASTEXITCODE -ne 0) {
        throw "Не удалось создать задачу «$TaskName». Запустите вручную или создайте задачу в Task Scheduler."
    }
    Write-Output "Ежедневная задача «$TaskName» зарегистрирована на $Time (schtasks)."
}

function Unregister-GroupGameTask([string]$TaskName) {
    & schtasks.exe /Delete /F /TN $TaskName 2>&1 | ForEach-Object { $_.Trim() }
    if ($LASTEXITCODE -ne 0) { Write-Output "Задача «$TaskName» не найдена или уже удалена." }
    else { Write-Output "Задача «$TaskName» удалена." }
}

function Write-BackupLog([string]$LogFile, [string]$Message) {
    $line = "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $Message"
    Write-Output $line
    try { Add-Content -Path $LogFile -Value $line -Encoding UTF8 } catch { }
}
