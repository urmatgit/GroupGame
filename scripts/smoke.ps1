# Group Game end-to-end smoke test.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\smoke.ps1
#   powershell ... -File scripts\smoke.ps1 -BaseUrl https://127.0.0.1:5443
# (сервер работает только по HTTPS; сертификат — самоподписанный dev)
#   powershell ... -File scripts\smoke.ps1 -NoBuild -KeepApiRunning
#
# If the API is not running it is started through scripts\run-api.ps1 (in the background),
# waited for readiness, exercised over real HTTP, and stopped again at the end.
# Exit code: 0 = all steps PASS, 1 = at least one FAIL (or the API never became ready).
param(
    [string]$BaseUrl = 'https://127.0.0.1:5443',
    [switch]$NoBuild,
    [switch]$KeepApiRunning,
    [int]$StartupTimeoutSeconds = 240
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_env.ps1')

$root = Split-Path -Parent $PSScriptRoot
$logFile = Join-Path $root '.local\smoke-api.log'
$errFile = Join-Path $root '.local\smoke-api.err.log'

$script:results = New-Object System.Collections.ArrayList
$script:apiProcess = $null
$script:apiWasStartedBySmoke = $false
$script:admin = $null
$script:player = $null
$script:player2 = $null
$script:createdGame = $null

# ---------------------------------------------------------------------------
# helpers
# ---------------------------------------------------------------------------

function Write-Step([string]$Name, [string]$Details) {
    Write-Host ("[PASS] " + $Name + $(if ($Details) { " — $Details" } else { '' })) -ForegroundColor Green
}

function Write-Fail([string]$Name, [string]$Message) {
    Write-Host ("[FAIL] " + $Name + " — " + $Message) -ForegroundColor Red
}

function Add-Result([string]$Name, [bool]$Ok, [string]$Message) {
    [void]$script:results.Add([pscustomobject]@{ Name = $Name; Ok = $Ok; Message = $Message })
}

function Step([string]$Name, [scriptblock]$Action) {
    try {
        $details = & $Action
        Add-Result $Name $true ([string]$details)
        Write-Step $Name ([string]$details)
        return $true
    } catch {
        Add-Result $Name $false $_.Exception.Message
        Write-Fail $Name $_.Exception.Message
        return $false
    }
}

function Invoke-Api {
    param(
        [string]$Method = 'GET',
        [string]$Path,
        [object]$Body = $null,
        [string]$Token = $null
    )

    # PowerShell 5.1 не устанавливает TLS к self-signed Kestrel, поэтому используем curl.exe -k.
    # Тело запроса передаём файлом: так кавычки JSON не ломаются при вызове нативного curl.
    $tmpOut = [System.IO.Path]::GetTempFileName()
    $arguments = @('-k', '-s', '-S', '-o', $tmpOut, '-w', '%{http_code}', '-X', $Method)
    if ($Token) { $arguments += @('-H', "Authorization: Bearer $Token") }
    if ($null -ne $Body) {
        $tmpBody = [System.IO.Path]::GetTempFileName()
        $jsonBody = ($Body | ConvertTo-Json -Depth 10 -Compress)
        [System.IO.File]::WriteAllText($tmpBody, $jsonBody, (New-Object System.Text.UTF8Encoding($false)))
        $arguments += @('-H', 'Content-Type: application/json; charset=utf-8', '--data-binary', "@$tmpBody")
    }
    $arguments += ($BaseUrl + $Path)

    $statusText = & curl.exe @arguments
    if ($tmpBody) { Remove-Item -Path $tmpBody -Force -ErrorAction SilentlyContinue }
    $status = 0
    if ($statusText -match '^\d{3}$') { $status = [int]$statusText }
    $content = ""
    if (Test-Path $tmpOut) {
        $content = Get-Content -Path $tmpOut -Raw -Encoding UTF8
        Remove-Item -Path $tmpOut -Force -ErrorAction SilentlyContinue
    }

    $json = $null
    if ($content) { try { $json = $content | ConvertFrom-Json } catch { } }

    return [pscustomobject]@{ Status = $status; Content = $content; Json = $json }
}

function Assert-Status {
    param($Response, [int[]]$Expected, [string]$StepName)
    if ($Expected -notcontains $Response.Status) {
        throw ("$StepName ожидал HTTP " + ($Expected -join '/') + ", получен $($Response.Status): " + (Shorten $Response.Content))
    }
}

function Shorten([string]$Text) {
    if (-not $Text) { return '<пусто>' }
    if ($Text.Length -le 600) { return $Text }
    return $Text.Substring(0, 600) + '…'
}

function Test-ApiReady {
    $statusText = & curl.exe -k -s -o NUL -w '%{http_code}' --max-time 3 "$BaseUrl/health"
    return ($statusText -eq '200')
}

function Test-ApiEndpointsReady {
    $statusText = & curl.exe -k -s -o NUL -w '%{http_code}' --max-time 5 "$BaseUrl/api/sports"
    return ($statusText -eq '200')
}

function Stop-ProcessTree([int]$ProcessId) {
    $children = Get-CimInstance Win32_Process -Filter "ParentProcessId = $ProcessId" -ErrorAction SilentlyContinue
    foreach ($child in $children) { Stop-ProcessTree -ProcessId ([int]$child.ProcessId) }
    Stop-Process -Id $ProcessId -Force -ErrorAction SilentlyContinue
}

function Start-SmokeApi {
    if (-not (Test-Path (Split-Path -Parent $logFile))) {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $logFile) | Out-Null
    }

    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'run-api.ps1'))
    if ($NoBuild) { $arguments += '-NoBuild' }

    Write-Host "API не отвечает на $BaseUrl/health — запускаю scripts\run-api.ps1 в фоне…" -ForegroundColor Yellow
    $script:apiProcess = Start-Process -FilePath 'powershell' -ArgumentList $arguments `
        -WorkingDirectory $root -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput $logFile -RedirectStandardError $errFile
    $script:apiWasStartedBySmoke = $true

    for ($i = 0; $i -lt $StartupTimeoutSeconds; $i++) {
        if (Test-ApiReady) { return $true }
        if ($script:apiProcess.HasExited) {
            throw ("scripts\run-api.ps1 завершился с кодом " + $script:apiProcess.ExitCode +
                   ". Лог: " + $logFile + " / " + $errFile)
        }
        Start-Sleep -Seconds 1
    }

    throw "API не поднялся за $StartupTimeoutSeconds секунд. Лог: $logFile / $errFile"
}

function Stop-SmokeApi {
    if (-not $script:apiWasStartedBySmoke -or $null -eq $script:apiProcess) { return }
    if ($KeepApiRunning) {
        Write-Host "API оставлен запущенным по -KeepApiRunning (PID $($script:apiProcess.Id))." -ForegroundColor Yellow
        return
    }

    Write-Host 'Останавливаю поднятый smoke-скриптом API…' -ForegroundColor DarkGray
    Stop-ProcessTree -ProcessId $script:apiProcess.Id
}

# ---------------------------------------------------------------------------
# demo credentials (see DatabaseInitializer / docs/API.md)
# ---------------------------------------------------------------------------

$adminEmail = 'admin@groupgame.local'
$adminPassword = 'Admin123!'
$playerEmail = 'player1@groupgame.local'
$playerPassword = 'Player123!'
$player2Email = 'player2@groupgame.local'

# ---------------------------------------------------------------------------
# run
# ---------------------------------------------------------------------------

$startedAt = Get-Date
Write-Host '=== Group Game smoke test ===' -ForegroundColor Cyan
Write-Host "Base URL: $BaseUrl"
Write-Host ''

try {
    $startedByScript = $false
    if (-not (Test-ApiReady)) {
        Start-SmokeApi | Out-Null
        $startedByScript = $true
    } else {
        Write-Host 'API уже запущен — использую его.' -ForegroundColor DarkGray
    }

    # Wait until the REST endpoints (not only liveness) answer.
    $ready = $false
    for ($i = 0; $i -lt 120; $i++) {
        if (Test-ApiEndpointsReady) { $ready = $true; break }
        Start-Sleep -Seconds 1
    }
    if (-not $ready) { throw 'API отвечает на /health, но /api/sports не вернул 200 — endpoints не зарегистрированы.' }

    Step 'GET /health' {
        $response = Invoke-Api -Path '/health'
        Assert-Status $response @(200) 'GET /health'
        'HTTP 200'
    } | Out-Null

    Step 'POST /api/auth/login (admin)' {
        $response = Invoke-Api -Method POST -Path '/api/auth/login' -Body @{ email = $adminEmail; password = $adminPassword }
        Assert-Status $response @(200) 'login admin'
        if (-not $response.Json.accessToken) { throw 'В ответе нет accessToken' }
        $script:admin = $response.Json
        $roles = @($script:admin.user.roles) -join ','
        "Administrator token получен (роли: $roles)"
    } | Out-Null

    Step 'POST /api/auth/login (player1)' {
        $response = Invoke-Api -Method POST -Path '/api/auth/login' -Body @{ email = $playerEmail; password = $playerPassword }
        Assert-Status $response @(200) 'login player1'
        if (-not $response.Json.accessToken) { throw 'В ответе нет accessToken' }
        $script:player = $response.Json
        "Player token получен (userId: $($script:player.user.id))"
    } | Out-Null

    Step 'POST /api/auth/login (player2)' {
        $response = Invoke-Api -Method POST -Path '/api/auth/login' -Body @{ email = $player2Email; password = $playerPassword }
        Assert-Status $response @(200) 'login player2'
        $script:player2 = $response.Json
        'Player2 token получен'
    } | Out-Null

    Step 'GET /api/sports' {
        $response = Invoke-Api -Path '/api/sports'
        Assert-Status $response @(200) 'GET /api/sports'
        $count = @($response.Json | ForEach-Object { $_ }).Count
        if ($count -lt 1) { throw 'Справочник видов спорта пуст' }
        "видов спорта: $count"
    } | Out-Null

    Step 'GET /api/games (каталог, пагинация)' {
        $response = Invoke-Api -Path '/api/games?page=1&pageSize=10'
        Assert-Status $response @(200) 'GET /api/games'
        if ($null -eq $response.Json.items) { throw 'Нет поля items (PagedResult)' }
        if ($null -eq $response.Json.totalCount) { throw 'Нет поля totalCount (PagedResult)' }
        "игр в каталоге: $(@($response.Json.items).Count), всего: $($response.Json.totalCount)"
    } | Out-Null

    Step 'POST /api/games (player1 с Premium)' {
        $sports = Invoke-Api -Path '/api/sports'
        Assert-Status $sports @(200) 'GET /api/sports'
        $sport = @($sports.Json)[0]
        $cities = Invoke-Api -Path '/api/cities'
        Assert-Status $cities @(200) 'GET /api/cities'
        $city = @($cities.Json)[0]
        $venues = Invoke-Api -Path "/api/venues?cityId=$($city.id)"
        Assert-Status $venues @(200) 'GET /api/venues'
        $venue = @($venues.Json)[0]

        $body = @{
            sportId                 = $sport.id
            name                    = "Smoke QA $(Get-Random -Maximum 99999)"
            venueId                 = $venue.id
            startDateTimeUtc        = (Get-Date).ToUniversalTime().AddDays(3).ToString('yyyy-MM-ddTHH:mm:ssZ')
            durationMinutes         = 120
            timeZoneId              = 'Europe/Moscow'
            maxPlayers              = 6
            priceAmount             = 300
            currency                = 'RUB'
            description             = 'Игра, созданная smoke-тестом'
            rules                   = 'Приходить вовремя'
            visibility              = 'Public'
            cancellationDeadlineHours = 3
        }

        $response = Invoke-Api -Method POST -Path '/api/games' -Body $body -Token $script:player.accessToken
        Assert-Status $response @(201) 'POST /api/games'
        if (-not $response.Json.id) { throw 'В ответе нет id созданной игры' }
        $script:createdGame = $response.Json
        "создана игра $($script:createdGame.id) ($($script:createdGame.name))"
    } | Out-Null

    if ($null -ne $script:createdGame) {
        Step 'GET /api/games/{id} (карточка созданной игры)' {
            $response = Invoke-Api -Path "/api/games/$($script:createdGame.id)" -Token $script:player.accessToken
            Assert-Status $response @(200) 'GET /api/games/{id}'
            "статус: $($response.Json.status), мест: $($response.Json.occupiedPlaces)/$($response.Json.maxPlayers)"
        } | Out-Null

        Step 'POST /api/games/{id}/join (player2)' {
            $response = Invoke-Api -Method POST -Path "/api/games/$($script:createdGame.id)/join" -Body @{} -Token $script:player2.accessToken
            Assert-Status $response @(201) 'join'
            "статус участия: $($response.Json.status)"
        } | Out-Null

        Step 'POST /api/games/{id}/join повторно → 409' {
            $response = Invoke-Api -Method POST -Path "/api/games/$($script:createdGame.id)/join" -Body @{} -Token $script:player2.accessToken
            Assert-Status $response @(409) 'повторный join'
            "код ошибки: $($response.Json.title)"
        } | Out-Null

        Step 'POST /api/games/{id}/leave (player2)' {
            $response = Invoke-Api -Method POST -Path "/api/games/$($script:createdGame.id)/leave" -Body @{} -Token $script:player2.accessToken
            Assert-Status $response @(200, 204) 'leave'
            "HTTP $($response.Status)"
        } | Out-Null

        Step 'GET /api/games/{id}/participants' {
            $response = Invoke-Api -Path "/api/games/$($script:createdGame.id)/participants" -Token $script:player.accessToken
            Assert-Status $response @(200) 'participants'
            "main: $(@($response.Json.main).Count), waitlist: $(@($response.Json.waitlist).Count)"
        } | Out-Null
    }

    Step 'GET /api/notifications (player1)' {
        $response = Invoke-Api -Path '/api/notifications?page=1&pageSize=10' -Token $script:player.accessToken
        Assert-Status $response @(200) 'GET /api/notifications'
        if ($null -eq $response.Json.items) { throw 'Нет поля items (PagedResult)' }
        "уведомлений: $(@($response.Json.items).Count)"
    } | Out-Null

    Step 'GET /api/admin/dashboard (admin)' {
        $response = Invoke-Api -Path '/api/admin/dashboard' -Token $script:admin.accessToken
        Assert-Status $response @(200) 'GET /api/admin/dashboard'
        'дашборд отвечает 200'
    } | Out-Null

    Step 'GET /api/admin/users (admin)' {
        $response = Invoke-Api -Path '/api/admin/users?page=1&pageSize=5' -Token $script:admin.accessToken
        Assert-Status $response @(200) 'GET /api/admin/users'
        "пользователей в ответе: $(@($response.Json.items).Count)"
    } | Out-Null

    Step 'POST /api/games без entitlement (player2) → 403' {
        $sports = Invoke-Api -Path '/api/sports'
        $sport = @($sports.Json)[0]
        $response = Invoke-Api -Method POST -Path '/api/games' -Body @{
            sportId          = $sport.id
            name             = "Smoke without entitlement $(Get-Random -Maximum 99999)"
            startDateTimeUtc = (Get-Date).ToUniversalTime().AddDays(5).ToString('yyyy-MM-ddTHH:mm:ssZ')
            durationMinutes  = 90
            timeZoneId       = 'Europe/Moscow'
            maxPlayers       = 8
            priceAmount      = 0
            currency         = 'RUB'
            visibility       = 'Public'
            cancellationDeadlineHours = 3
        } -Token $script:player2.accessToken
        Assert-Status $response @(403) 'создание игры без права'
        "код ошибки: $($response.Json.title)"
    } | Out-Null

    if ($null -ne $script:createdGame) {
        Step 'POST /api/games/{id}/cancel (организатор)' {
            $response = Invoke-Api -Method POST -Path "/api/games/$($script:createdGame.id)/cancel" -Body @{ reason = 'Smoke-тест' } -Token $script:player.accessToken
            Assert-Status $response @(200, 204) 'cancel'
            "HTTP $($response.Status)"
        } | Out-Null

        Step 'POST join в отменённую игру → 422' {
            $response = Invoke-Api -Method POST -Path "/api/games/$($script:createdGame.id)/join" -Body @{} -Token $script:player2.accessToken
            Assert-Status $response @(422) 'join cancelled'
            "код ошибки: $($response.Json.title)"
        } | Out-Null
    }

    Step 'POST /api/auth/logout (player1)' {
        $refreshToken = $script:player.refreshToken
        if (-not $refreshToken) { throw 'Нет refreshToken для logout' }
        $response = Invoke-Api -Method POST -Path '/api/auth/logout' -Body @{ refreshToken = $refreshToken } -Token $script:player.accessToken
        Assert-Status $response @(200, 204) 'logout'
        "HTTP $($response.Status)"
    } | Out-Null
}
catch {
    Add-Result 'Сквозной прогон' $false $_.Exception.Message
    Write-Fail 'Сквозной прогон' $_.Exception.Message
}
finally {
    Stop-SmokeApi
}

# ---------------------------------------------------------------------------
# summary
# ---------------------------------------------------------------------------

$passed = @($script:results | Where-Object { $_.Ok }).Count
$failed = @($script:results | Where-Object { -not $_.Ok }).Count
$duration = [int]((Get-Date) - $startedAt).TotalSeconds

Write-Host ''
Write-Host '=== Итог ===' -ForegroundColor Cyan
Write-Host ("PASS: {0}  FAIL: {1}  ({2} c)" -f $passed, $failed, $duration) -ForegroundColor $(if ($failed -eq 0) { 'Green' } else { 'Red' })

if ($failed -gt 0) {
    Write-Host ''
    Write-Host 'Проваленные шаги:' -ForegroundColor Red
    foreach ($item in @($script:results | Where-Object { -not $_.Ok })) {
        Write-Host (" - " + $item.Name + ": " + $item.Message) -ForegroundColor Red
    }
    exit 1
}

Write-Host 'Все smoke-шаги прошли успешно.' -ForegroundColor Green
exit 0
