#requires -Version 5.1
<#
.SYNOPSIS
    Собирает и публикует Production-артефакты Group Game в GitHub Release.

.DESCRIPTION
    Отдельный скрипт от release-test.ps1:
      1. pulish API linux-x64 (Production appsettings);
      2. собирает web с относительным /api (один домен mygroupgame.ru);
      3. собирает EF migration bundle (efbundle);
      4. упаковывает groupgame-prod-<Version>.zip;
      5. находит существующий Release (его должен создать release-test.ps1)
         или создаёт новый;
      6. загружает prod ZIP/SHA и серверные скрипты install-prod/update-prod.

.EXAMPLE
    $env:GITHUB_TOKEN = '<token>'
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release-prod.ps1 `
        -Version 2026.12.11 -SkipBuild
#>
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9]{4}\.[0-9]{2}\.[0-9]{2}[A-Za-z0-9._-]*$')]
    [string]$Version,

    [string]$Repo = 'urmatgit/GroupGame',
    [string]$Token = $env:GITHUB_TOKEN,
    [string]$Tag = '',
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Tag)) { $Tag = "v$Version" }
if ([string]::IsNullOrWhiteSpace($Token)) { throw 'Задайте $env:GITHUB_TOKEN или -Token.' }

$apiProject = Join-Path $root 'src\GroupGame.Api\GroupGame.Api.csproj'
$webDir = Join-Path $root 'apps\admin-web'
$prodDir = Join-Path $root 'artifacts\prod'
$releaseDir = Join-Path $root 'artifacts\releases'
New-Item -ItemType Directory -Force $prodDir, $releaseDir | Out-Null

if (-not $SkipBuild) {
    Write-Host '==> publish API linux-x64' -ForegroundColor Cyan
    $apiOut = Join-Path $prodDir 'api'
    Remove-Item $apiOut -Recurse -Force -ErrorAction SilentlyContinue
    & dotnet publish $apiProject -c Release -r linux-x64 --self-contained -o $apiOut `
        --nologo -p:UseSharedCompilation=false -p:ServerGarbageCollection=true
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish завершился с ошибкой' }

    Write-Host '==> build web (relative /api)' -ForegroundColor Cyan
    Remove-Item Env:VITE_API_BASE_URL -ErrorAction SilentlyContinue
    Push-Location $webDir
    try {
        & npm run build
        if ($LASTEXITCODE -ne 0) { throw 'npm run build завершился с ошибкой' }
    } finally { Pop-Location }
    $webOut = Join-Path $prodDir 'web'
    Remove-Item $webOut -Recurse -Force -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $webDir 'dist') $webOut -Recurse

    Write-Host '==> build EF migration bundle' -ForegroundColor Cyan
    $oldEnv = $env:ASPNETCORE_ENVIRONMENT
    $oldJwt = $env:Jwt__SigningKey
    $env:ASPNETCORE_ENVIRONMENT = 'Production'
    $env:Jwt__SigningKey = 'design-time-only-signing-key-32chars-minimum'
    try {
        & dotnet ef migrations bundle -p (Join-Path $root 'src\GroupGame.Infrastructure') `
            -s $apiProject --configuration Release -r linux-x64 --self-contained `
            -o (Join-Path $prodDir 'efbundle') --force
        if ($LASTEXITCODE -ne 0) { throw 'dotnet ef migrations bundle завершился с ошибкой' }
    } finally {
        if ($null -eq $oldEnv) { Remove-Item Env:ASPNETCORE_ENVIRONMENT -ErrorAction SilentlyContinue }
        else { $env:ASPNETCORE_ENVIRONMENT = $oldEnv }
        if ($null -eq $oldJwt) { Remove-Item Env:Jwt__SigningKey -ErrorAction SilentlyContinue }
        else { $env:Jwt__SigningKey = $oldJwt }
    }
}

foreach ($required in @('api\GroupGame.Api', 'web\index.html', 'efbundle')) {
    if (-not (Test-Path (Join-Path $prodDir $required))) { throw "Нет artifacts\prod\$required — выполните скрипт без -SkipBuild." }
}

Write-Host '==> package production ZIP' -ForegroundColor Cyan
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'scripts\package-release.ps1') `
    -Environment prod -Version $Version -Tag $Tag
if ($LASTEXITCODE -ne 0) { throw 'Упаковка production-релиза завершилась с ошибкой' }

$zip = Join-Path $releaseDir "groupgame-prod-$Version.zip"
$sha = "$zip.sha256"

$payload = @{
    tag_name = $Tag
    name = "Group Game $Version"
    body = "Production artifacts: linux-x64 API, web with relative /api, EF migration bundle and server install/update scripts."
    draft = $false
    prerelease = $false
    target_commitish = 'master'
} | ConvertTo-Json -Compress
$payloadFile = Join-Path $env:TEMP 'groupgame-prod-release-payload.json'
$responseFile = Join-Path $env:TEMP 'groupgame-prod-release-response.json'
[IO.File]::WriteAllText($payloadFile, $payload, (New-Object System.Text.UTF8Encoding($false)))

$code = & curl.exe -sS --max-time 30 -o $responseFile -w '%{http_code}' `
    -H "Authorization: Bearer $Token" -H 'Accept: application/vnd.github+json' `
    "https://api.github.com/repos/$Repo/releases/tags/$Tag"
$release = $null
if ($code -eq '200') {
    $release = Get-Content $responseFile -Raw | ConvertFrom-Json
    Write-Host "==> использую существующий Release $Tag" -ForegroundColor Cyan
} else {
    Write-Host "==> создаю Release $Tag" -ForegroundColor Cyan
    $code = & curl.exe -sS --max-time 60 -o $responseFile -w '%{http_code}' -X POST `
        -H "Authorization: Bearer $Token" -H 'Accept: application/vnd.github+json' `
        -H 'Content-Type: application/json' --data-binary "@$payloadFile" `
        "https://api.github.com/repos/$Repo/releases"
    if ($code -ne '201') { Get-Content $responseFile -Raw | Write-Host; throw "GitHub release: HTTP $code" }
    $release = Get-Content $responseFile -Raw | ConvertFrom-Json
}
$releaseId = $release.id
Remove-Item $payloadFile, $responseFile -Force -ErrorAction SilentlyContinue
if (-not $releaseId) { throw 'Не удалось получить id Release' }

function Send-Asset([string]$Path, [string]$Name, [string]$ContentType) {
    Write-Host "    upload $Name" -ForegroundColor DarkGray
    # GitHub assets must be LF even if a Windows checkout produced CRLF; otherwise
    # bash on the VPS fails with "#!/usr/bin/env: No such file or directory".
    $uploadPath = $Path
    $temporaryPath = $null
    if ($Name.EndsWith('.sh', [System.StringComparison]::OrdinalIgnoreCase)) {
        $normalizedText = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
        $normalizedText = $normalizedText.Replace("`r`n", "`n").Replace("`r", "`n")
        $temporaryPath = [System.IO.Path]::GetTempFileName()
        [System.IO.File]::WriteAllText($temporaryPath, $normalizedText, (New-Object System.Text.UTF8Encoding($false)))
        $uploadPath = $temporaryPath
    }
    $existing = @($release.assets) | Where-Object { $_.name -eq $Name } | Select-Object -First 1
    if ($existing) {
        $deleteCode = & curl.exe -sS -X DELETE -o NUL -w '%{http_code}' --max-time 60 `
            -H "Authorization: Bearer $Token" `
            "https://api.github.com/repos/$Repo/releases/assets/$($existing.id)"
        if ($deleteCode -notin @('204', '404')) {
            throw "Не удалось заменить существующий asset ${Name}: HTTP $deleteCode"
        }
    }
    $uri = "https://uploads.github.com/repos/$Repo/releases/$releaseId/assets?name=$([Uri]::EscapeDataString($Name))"
    $uploadCode = & curl.exe -sS -X POST --max-time 300 -o NUL -w '%{http_code}' `
        -H "Authorization: Bearer $Token" `
        -H "Content-Type: $ContentType" --data-binary "@$uploadPath" $uri
    $uploadExit = $LASTEXITCODE
    if ($temporaryPath) { Remove-Item $temporaryPath -Force -ErrorAction SilentlyContinue }
    if ($uploadExit -ne 0 -or $uploadCode -notin @('201', '200')) {
        throw "Не удалось загрузить $Name`: HTTP $uploadCode"
    }
}

Send-Asset $zip "groupgame-prod-$Version.zip" 'application/zip'
Send-Asset $sha "groupgame-prod-$Version.zip.sha256" 'text/plain'
Send-Asset (Join-Path $root 'deploy\scripts\install-prod-vps.sh') 'install-prod-vps.sh' 'text/x-shellscript'
Send-Asset (Join-Path $root 'deploy\scripts\update-prod-from-release.sh') 'update-prod-from-release.sh' 'text/x-shellscript'

Write-Host ''
Write-Host "Готово: https://github.com/$Repo/releases/tag/$Tag" -ForegroundColor Green
Write-Host "Production ZIP: $zip"
Get-Content $sha
