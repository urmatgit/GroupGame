# Registers the Windows scheduled task "groupgame test": every 2 hours, daily,
# while the current user is signed in.
$ErrorActionPreference = 'Stop'

$taskName = 'groupgame test'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$runner = Join-Path $root 'scripts\automation\run-groupgame-test.ps1'
$configPath = Join-Path $root '.local\automation\config.json'

if (-not (Test-Path $runner)) { throw "Runner not found: $runner" }
if (-not (Test-Path $configPath)) { throw "Config not found: $configPath" }

$action = New-ScheduledTaskAction -Execute 'powershell.exe' `
    -Argument ('-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "{0}"' -f $runner) `
    -WorkingDirectory $root

$trigger = New-ScheduledTaskTrigger -Once -At ((Get-Date).AddMinutes(1)) `
    -RepetitionInterval (New-TimeSpan -Hours 2) `
    -RepetitionDuration (New-TimeSpan -Days 3650)

$principal = New-ScheduledTaskPrincipal `
    -UserId ([System.Security.Principal.WindowsIdentity]::GetCurrent().Name) `
    -LogonType Interactive -RunLevel Limited

$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -MultipleInstances IgnoreNew `
    -ExecutionTimeLimit (New-TimeSpan -Hours 1) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries

Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger `
    -Principal $principal -Settings $settings -Force `
    -Description 'groupgame test: live E2E scenario on https://mygroupgame.ru every 2 hours' | Out-Null

$task = Get-ScheduledTask -TaskName $taskName
$info = Get-ScheduledTaskInfo -TaskName $taskName
Write-Output ("Task:      " + $task.TaskName)
Write-Output ("State:     " + $task.State)
Write-Output ("Next run:  " + $info.NextRunTime)
Write-Output ("Runner:    " + $runner)
Write-Output ("Logs:      " + (Join-Path $root '.local\automation\logs'))
