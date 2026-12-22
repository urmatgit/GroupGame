# Shared environment for local (DSH sandbox) development of Group Game.
# Dot-source this file from other scripts:  . (Join-Path $PSScriptRoot '_env.ps1')

$script:RepoRoot = Split-Path -Parent $PSScriptRoot
if (-not $script:RepoRoot) { $script:RepoRoot = 'C:\Git\My\GroupGame' }

$env:DOTNET_CLI_HOME = Join-Path $script:RepoRoot '.dotnet-home'
$env:NUGET_PACKAGES  = Join-Path $script:RepoRoot '.nuget-packages'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:MSBUILDDISABLENODEREUSE = '1'
$env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'

# Corporate proxy: keep credentials out of the repository. The file is git-ignored.
$proxyFile = Join-Path $script:RepoRoot '.local\proxy.env'
if (Test-Path $proxyFile) {
    Get-Content $proxyFile | Where-Object { $_ -match '=' -and $_ -notmatch '^\s*#' } | ForEach-Object {
        $name, $value = $_ -split '=', 2
        if (-not [Environment]::GetEnvironmentVariable($name.Trim())) {
            [Environment]::SetEnvironmentVariable($name.Trim(), $value.Trim())
        }
    }
}

if (-not $env:NO_PROXY) { $env:NO_PROXY = 'localhost,127.0.0.1,::1,[::1]' }

# Режимы запуска (scripts/run-api.ps1 -Mode Development|Test|Production):
#   Development/Test -> база GroupeGameBaseTest (демо-данные, симулятор оплаты включён);
#   Production       -> база GroupeGameBase (демо-данных нет; оплата — внешний реальный провайдер,
#                       пока не выбран -> Payments:Provider=Disabled и ручная активация админом).
# Для интеграционных тестов — отдельная база GroupeGame_test (не пересекается с режимами запуска).
# Локальные пароли БД и прочие секреты — только в git-ignored .local/db.env.
$dbEnvFile = Join-Path $script:RepoRoot '.local\db.env'
if (Test-Path $dbEnvFile) {
    Get-Content $dbEnvFile | Where-Object { $_ -match '=' -and $_ -notmatch '^\s*#' } | ForEach-Object {
        $name, $value = $_ -split '=', 2
        [Environment]::SetEnvironmentVariable($name.Trim(), $value.Trim())
    }
}
if (-not $env:GROUPGAME_DEV_CONNECTION) {
    $env:GROUPGAME_DEV_CONNECTION = 'Host=127.0.0.1;Port=5432;Database=GroupeGameBaseTest;Username=postgres'
}
if (-not $env:GROUPGAME_TEST_CONNECTION) {
    $env:GROUPGAME_TEST_CONNECTION = 'Host=127.0.0.1;Port=5432;Database=GroupeGame_test;Username=postgres'
}
$env:ASPNETCORE_ENVIRONMENT = 'Development'

# ---------- HTTPS-only dev environment ----------
# Все сервисы работают только по HTTPS. Dev-сертификат лежит в .local\certs (git-ignored),
# создать/обновить: powershell -File scripts\certs.ps1
$script:CertDir = Join-Path $script:RepoRoot '.local\certs'
$script:DevPfxPath = Join-Path $script:CertDir 'groupgame-dev.pfx'
$script:DevPfxPasswordPath = Join-Path $script:CertDir 'password.txt'

$env:GROUPGAME_API_URL = 'https://127.0.0.1:5443'
$env:GROUPGAME_WEB_URL = 'https://127.0.0.1:5173'
$env:GROUPGAME_EXPO_WEB_URL = 'https://127.0.0.1:8082'
$env:GROUPGAME_DEV_CERT = $script:DevPfxPath
if (Test-Path $script:DevPfxPasswordPath) {
    $env:GROUPGAME_DEV_CERT_PASSWORD = (Get-Content $script:DevPfxPasswordPath -Raw).Trim()
}

# PowerShell 5.1 не умеет TLS к локальным self-signed серверам, поэтому служебные HTTPS-запросы
# в ps1-скриптах выполняются через curl.exe -k (см. smoke.ps1, export-openapi.ps1).
[System.Net.ServicePointManager]::ServerCertificateValidationCallback = { $true }
[System.Net.ServicePointManager]::SecurityProtocol = `
    [System.Net.SecurityProtocolType]::Tls12 -bor [System.Net.SecurityProtocolType]::Tls11