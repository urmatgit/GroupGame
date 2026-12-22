#requires -Version 5.1
<#
.SYNOPSIS
    Собирает Test-релиз Group Game и загружает его в GitHub Release.

.DESCRIPTION
    Делает то же, что ручной релиз:
      1. dotnet publish API под linux-x64;
      2. копирует собранный web (apps/admin-web/dist);
      3. собирает APK (если -ApkPath не задан — через scripts/build-apk.ps1);
      4. упаковывает groupgame-test-<Version>.zip + .sha256;
      5. создаёт Release v<Version> и загружает ZIP, SHA, update-test.sh и APK.

.EXAMPLE
    $env:GITHUB_TOKEN = '<token>'
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release-test.ps1 `
        -Version 2026.12.04 -BuildApk

.EXAMPLE
    # без пересборки, загрузить готовые артефакты
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts\release-test.ps1 `
        -Version 2026.12.04 -SkipBuild `
        -ApkPath artifacts\mobile\groupgame-mobile-test-2026.12.04.apk
#>
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9]{4}\.[0-9]{2}\.[0-9]{2}[A-Za-z0-9._-]*$')]
    [string]$Version,

    [string]$ApiUrl = 'https://test.mygroupgame.ru',
    [string]$Repo = 'urmatgit/GroupGame',
    [string]$Token = $env:GITHUB_TOKEN,
    [string]$ApkPath = '',
    [switch]$BuildApk,
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$tag = "v$Version"
$outDir = Join-Path $root 'artifacts\releases'
$testDir = Join-Path $root 'artifacts\test'
$updater = Join-Path $root 'deploy\scripts\update-test-from-release.sh'
$installTest = Join-Path $root 'deploy\scripts\install-test-vps.sh'
New-Item -ItemType Directory -Force $outDir | Out-Null

if ([string]::IsNullOrWhiteSpace($Token)) {
    throw 'Задайте $env:GITHUB_TOKEN или -Token <token>.'
}

if (-not $SkipBuild) {
    Write-Host '==> dotnet publish linux-x64' -ForegroundColor Cyan
    $apiOut = Join-Path $testDir 'api'
    Remove-Item $apiOut -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force $apiOut | Out-Null
    & dotnet publish (Join-Path $root 'src\GroupGame.Api\GroupGame.Api.csproj') `
        -c Release -r linux-x64 --self-contained -o $apiOut --nologo -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish завершился с ошибкой.' }

    $webOut = Join-Path $testDir 'web'
    Remove-Item $webOut -Recurse -Force -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $root 'apps\admin-web\dist') $webOut -Recurse
}

if ($BuildApk -and [string]::IsNullOrWhiteSpace($ApkPath)) {
    Write-Host '==> build APK' -ForegroundColor Cyan
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'scripts\build-apk.ps1') `
        -ApiUrl $ApiUrl -Format apk -Variant Release -Arch arm64-v8a -NoPrebuild
    if ($LASTEXITCODE -ne 0) { throw 'Сборка APK завершилась с ошибкой.' }
    $ApkPath = Join-Path $root 'apps\mobile\dist\groupgame-mobile-0.1.0-arm64-v8a-apk.apk'
}

Write-Host '==> package release ZIP' -ForegroundColor Cyan
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'scripts\package-release.ps1') `
    -Environment test -Version $Version -Tag $tag
if ($LASTEXITCODE -ne 0) { throw 'Упаковка релиза завершилась с ошибкой.' }

$zip = Join-Path $outDir "groupgame-test-$Version.zip"
$sha = "$zip.sha256"
$apkFinal = ''
if (-not [string]::IsNullOrWhiteSpace($ApkPath)) {
    if (-not (Test-Path $ApkPath)) { throw "APK не найден: $ApkPath" }
    $apkFinal = Join-Path $outDir "groupgame-mobile-test-$Version.apk"
    Copy-Item $ApkPath $apkFinal -Force
}

Write-Host '==> GitHub release' -ForegroundColor Cyan
$headers = @{
    Authorization = "Bearer $Token"
    Accept        = 'application/vnd.github+json'
    'User-Agent'  = 'groupgame-release-script'
}
$payload = @{
    tag_name         = $tag
    name             = "Group Game $Version"
    body             = 'Group Game Release: Test and Production artifacts, server install/update scripts.'
    draft            = $false
    prerelease       = $false
    target_commitish = 'master'
} | ConvertTo-Json -Compress

$payloadFile = Join-Path ([System.IO.Path]::GetTempPath()) 'groupgame-release-payload.json'
[System.IO.File]::WriteAllText($payloadFile, $payload, (New-Object System.Text.UTF8Encoding($false)))
$releaseFile = Join-Path ([System.IO.Path]::GetTempPath()) 'groupgame-release-response.json'
$code = & curl.exe -sS --max-time 60 -o $releaseFile -w '%{http_code}' -X POST `
    -H "Authorization: Bearer $Token" -H 'Accept: application/vnd.github+json' `
    -H 'Content-Type: application/json' --data-binary "@$payloadFile" `
    "https://api.github.com/repos/$Repo/releases"
if ($code -ne '201') {
    Get-Content $releaseFile -Raw | Write-Host
    throw "GitHub release: HTTP $code"
}
$release = Get-Content $releaseFile -Raw | ConvertFrom-Json
Remove-Item $payloadFile, $releaseFile -Force -ErrorAction SilentlyContinue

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
    $uri = "https://uploads.github.com/repos/$Repo/releases/$($release.id)/assets?name=$([Uri]::EscapeDataString($Name))"
    $uploadCode = & curl.exe -sS -X POST --max-time 300 -o NUL -w '%{http_code}' `
        -H "Authorization: Bearer $Token" `
        -H "Content-Type: $ContentType" --data-binary "@$uploadPath" $uri
    $uploadExit = $LASTEXITCODE
    if ($temporaryPath) { Remove-Item $temporaryPath -Force -ErrorAction SilentlyContinue }
    if ($uploadExit -ne 0 -or $uploadCode -notin @('201', '200')) {
        throw "Не удалось загрузить $Name`: HTTP $uploadCode"
    }
}

Send-Asset $zip "groupgame-test-$Version.zip" 'application/zip'
Send-Asset $sha "groupgame-test-$Version.zip.sha256" 'text/plain'
Send-Asset $updater 'update-test-from-release.sh' 'text/x-shellscript'
Send-Asset $installTest 'install-test-vps.sh' 'text/x-shellscript'
if ($apkFinal) { Send-Asset $apkFinal "groupgame-mobile-test-$Version.apk" 'application/vnd.android.package-archive' }

Write-Host ''
Write-Host "Готово: https://github.com/$Repo/releases/tag/$tag" -ForegroundColor Green
Write-Host "SHA256: $(Get-Content $sha -Raw)" -ForegroundColor Gray
if ($apkFinal) { Write-Host "APK: $apkFinal" -ForegroundColor Gray }
