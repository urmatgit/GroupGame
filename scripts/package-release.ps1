#requires -Version 5.1
<#
.SYNOPSIS
    Упаковывает артефакты Group Game в ZIP-релиз для доставки на VPS по HTTPS.

.DESCRIPTION
    Используется, когда SSH/SCP из корпоративной сети запрещены:
      1. publish-production.ps1 собирает artifacts\<prod|test>\api и web;
      2. этот скрипт кладёт api, web, efbundle, deploy/ и VERSION в один ZIP;
      3. ZIP загружается в GitHub Release / S3 / файловое хранилище по HTTPS;
      4. на VPS архив скачивается через curl и распаковывается;
      5. deploy/scripts/deploy-release.sh раскладывает файлы и перезапускает systemd.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package-release.ps1 `
        -Environment prod -Version 2026.11.30
#>
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('prod', 'test')]
    [string]$Environment,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[A-Za-z0-9._-]+$')]
    [string]$Version,

    [string]$ArtifactsRoot = 'artifacts',
    [string]$OutputDir = 'artifacts\releases',
    [string]$Tag = ''
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($Tag)) { $Tag = "v$Version" }
$root = Split-Path -Parent $PSScriptRoot
$artifactDir = Join-Path $root (Join-Path $ArtifactsRoot $Environment)
$apiDir = Join-Path $artifactDir 'api'
$webDir = Join-Path $artifactDir 'web'
$efbundle = Join-Path $artifactDir 'efbundle'
$deployDir = Join-Path $root 'deploy'

if (-not (Test-Path (Join-Path $apiDir 'GroupGame.Api'))) {
    throw "Нет $apiDir\GroupGame.Api. Сначала выполните scripts\publish-production.ps1 -OutputDir artifacts\$Environment."
}
if (-not (Test-Path (Join-Path $webDir 'index.html'))) {
    throw "Нет $webDir\index.html. Соберите web через scripts\publish-production.ps1."
}

$outDir = Join-Path $root $OutputDir
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$staging = Join-Path ([System.IO.Path]::GetTempPath()) ("groupgame-release-{0}-{1}" -f $Environment, $Version)
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
New-Item -ItemType Directory -Force -Path $staging | Out-Null

Write-Output "==> staging: $staging"
Copy-Item $apiDir (Join-Path $staging 'api') -Recurse
Copy-Item $webDir (Join-Path $staging 'web') -Recurse
Copy-Item $deployDir (Join-Path $staging 'deploy') -Recurse

# Windows checkout может содержать CRLF; shell/systemd/env/nginx на Linux должны получить LF.
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
Get-ChildItem (Join-Path $staging 'deploy') -Recurse -File |
    Where-Object { $_.Extension -in @('.sh', '.conf', '.service', '.timer', '.example', '.env', '.md') } |
    ForEach-Object {
        $content = [System.IO.File]::ReadAllText($_.FullName).Replace("`r`n", "`n").Replace("`r", "`n")
        [System.IO.File]::WriteAllText($_.FullName, $content, $utf8NoBom)
    }

if (Test-Path $efbundle) {
    Copy-Item $efbundle (Join-Path $staging 'efbundle')
} elseif ($Environment -eq 'prod') {
    Write-Output 'ВНИМАНИЕ: artifacts\prod\efbundle не найден — миграции Production нужно будет собрать отдельно.'
}

# Не тащим в релиз чужие секреты/кеши, если они случайно оказались в deploy.
Get-ChildItem $staging -Recurse -File -Force |
    Where-Object { $_.Name -match '\.(env|secret|key)$' -and $_.Name -notlike '*.example' } |
    ForEach-Object { Remove-Item $_.FullName -Force; Write-Output "удалён секрет из релиза: $($_.FullName)" }

$versionFile = Join-Path $staging 'VERSION'
@(
    "environment=$Environment"
    "version=$Version"
    "tag=$Tag"
    "builtAtUtc=$([DateTime]::UtcNow.ToString('o'))"
    "sourceCommit=$(git -C $root rev-parse --short HEAD 2>$null)"
) | Set-Content -Path $versionFile -Encoding ASCII

$zipName = "groupgame-$Environment-$Version.zip"
$zipPath = Join-Path $outDir $zipName
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }

Write-Output "==> compress: $zipPath"
Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zipPath -CompressionLevel Optimal
Remove-Item $staging -Recurse -Force

$hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$shaPath = "$zipPath.sha256"
[System.IO.File]::WriteAllText($shaPath, "$hash  $zipName`n", (New-Object System.Text.UTF8Encoding($false)))

$sizeMb = [math]::Round((Get-Item $zipPath).Length / 1MB, 1)
Write-Output ''
Write-Output "Готово: $zipPath ($sizeMb МБ)"
Write-Output "SHA256: $zipPath.sha256"
Write-Output ''
Write-Output 'Загрузите ZIP и .sha256 в HTTPS-хранилище, например GitHub Release:'
Write-Output "  gh release create $Tag $zipPath $shaPath --repo <owner>/<repo> --title `"Group Game $Environment $Version`""
Write-Output 'Или загрузите файлы через веб-интерфейс GitHub → Releases.'
Write-Output 'На VPS скачайте оба файла через curl и проверьте: sha256sum -c <файл>.sha256'
