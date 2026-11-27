from pathlib import Path

p = Path(r"C:\Git\My\GroupGame\scripts\build-apk.ps1")
text = p.read_bytes().decode("utf-8-sig" if p.read_bytes()[:3] == b"\xef\xbb\xbf" else "utf-8")
text = text.replace("\r\n", "\n")

# --- 1. header documentation -------------------------------------------------
old_header = """# Собирает standalone APK мобильного клиента (apps/mobile) для установки на телефон.
#
# Запуск (из корня репозитория):
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\build-apk.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\build-apk.ps1 -ApiUrl https://192.168.1.50:5443 -Clean
#"""
new_header = """# Собирает APK/AAB мобильного клиента (apps/mobile) — вручную.
#
# Запуск (из корня репозитория):
#   # Тестовая сборка для установки на телефон (debug-подпись, dev API):
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\build-apk.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\build-apk.ps1 -ApiUrl https://192.168.1.50:5443 -Clean
#
#   # PRODUCTION-сборка для публикации (release-keystore, публичный HTTPS API, без dev-сертификата):
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\\build-apk.ps1 `
#       -Production -ApiUrl https://api.groupgame.example `
#       -KeystorePath .local\\release\\groupgame-release.keystore `
#       -KeystorePassword <store-pass> -KeyAlias groupgame -KeyPassword <key-pass> `
#       -VersionCode 2 -Format aab -Clean
#"""
if old_header in text:
    text = text.replace(old_header, new_header, 1)
    print("OK header")
else:
    print("WARN header")

# --- 2. params --------------------------------------------------------------
old_params = """param(
    [string]$ApiUrl = 'https://127.0.0.1:5443',
    [string]$Arch = 'arm64-v8a',
    [string]$Variant = 'Release',
    [switch]$Clean,
    [switch]$NoPrebuild
)"""
new_params = """param(
    [string]$ApiUrl = 'https://127.0.0.1:5443',
    [string]$Arch = 'arm64-v8a',
    [string]$Variant = 'Release',
    [switch]$Clean,
    [switch]$NoPrebuild,
    # --- production-публикация (release-подпись, без dev-сертификата) ---
    [switch]$Production,
    [string]$KeystorePath = '',
    [string]$KeystorePassword = '',
    [string]$KeyAlias = '',
    [string]$KeyPassword = '',
    [ValidateSet('apk', 'aab', 'both')]
    [string]$Format = 'apk',
    [int]$VersionCode = 0
)"""
if old_params in text:
    text = text.replace(old_params, new_params, 1)
    print("OK params")
else:
    print("WARN params")

# --- 3. validation block after versions -------------------------------------
anchor = "$ninjaVersion = '1.12.1'\n"
validation = """$ninjaVersion = '1.12.1'

# --- Валидация production-параметров публикации -------------------------------------------
if ($Production) {
    if ($ApiUrl -notmatch '^https://') {
        throw 'Для -Production ApiUrl должен быть публичным HTTPS-адресом API (https://...).'
    }
    if ($ApiUrl -match '://(127\\.0\\.0\\.1|localhost)([:/]|$)') {
        Write-Output 'ВНИМАНИЕ: production-сборка указывает на localhost — это допустимо только для проверки.'
    }
    if ([string]::IsNullOrWhiteSpace($KeystorePath)) {
        throw 'Для -Production укажите -KeystorePath (release-keystore для подписи).'
    }
    if (-not (Test-Path $KeystorePath)) {
        throw "Keystore не найден: $KeystorePath. Создайте его через keytool (см. docs/DEPLOYMENT.md)."
    }
    if ([string]::IsNullOrWhiteSpace($KeystorePassword)) { throw 'Укажите -KeystorePassword.' }
    if ([string]::IsNullOrWhiteSpace($KeyAlias)) { throw 'Укажите -KeyAlias.' }
    if ([string]::IsNullOrWhiteSpace($KeyPassword)) { $KeyPassword = $KeystorePassword }
    if ($VersionCode -lt 0 -or $VersionCode -gt 2100000000) { throw 'VersionCode должен быть от 1 до 2100000000.' }
    if ($Variant -ne 'Release') { throw 'Production-сборка выполняется только для Release.' }
    Write-Step 'Режим: PRODUCTION (release-подпись, без доверия dev-сертификату).'
}
"""
if anchor in text:
    text = text.replace(anchor, validation, 1)
    print("OK validation")
else:
    print("WARN validation anchor")

# --- 4. Apply-PrebuildPatches signature + cert branch -----------------------
text = text.replace(
    "function Apply-PrebuildPatches([string]$Sdk) {",
    "function Apply-PrebuildPatches([string]$Sdk, [switch]$Production) {", 1)
old_cert = "    Set-TrustDevCertificate\n"
new_cert = """    if ($Production) {
        Remove-DevCertificateTrust
    }
    else {
        Set-TrustDevCertificate
    }
"""
if "    Set-TrustDevCertificate\n" in text:
    text = text.replace("    Set-TrustDevCertificate\n", new_cert, 1)
    print("OK cert branch")
else:
    print("WARN cert branch")

# --- 5. helpers before main -------------------------------------------------
helpers = '''# --- Production-подпись и очистка dev-доверия ----------------------------------------------

function Remove-DevCertificateTrust {
    # В production-сборке не доверяем локальному dev-сертификату и не включаем его в APK/AAB.
    $rawDir = Join-Path $android 'app\\src\\main\\res\\raw'
    $xmlDir = Join-Path $android 'app\\src\\main\\res\\xml'
    $pem = Join-Path $rawDir 'groupgame_dev_cert.pem'
    $config = Join-Path $xmlDir 'network_security_config.xml'
    if (Test-Path $pem) { Remove-Item $pem -Force }
    if (Test-Path $config) { Remove-Item $config -Force }
    $manifest = Join-Path $android 'app\\src\\main\\AndroidManifest.xml'
    if (Test-Path $manifest) {
        $content = [System.IO.File]::ReadAllText($manifest)
        $content = $content.Replace(' android:networkSecurityConfig="@xml/network_security_config"', '')
        [System.IO.File]::WriteAllText($manifest, $content, (New-Object System.Text.UTF8Encoding($false)))
    }
}

function ConvertTo-GradleString([string]$Value) {
    return $Value.Replace('\\', '\\\\').Replace('"', '\\"').Replace('$', '\\$')
}

function Set-ProductionSigning {
    $buildGradle = Join-Path $android 'app\\build.gradle'
    if (-not (Test-Path $buildGradle)) { throw 'app\\build.gradle не найден после prebuild.' }
    $keystoreFull = (Resolve-Path $KeystorePath).Path.Replace('\\', '/')
    if ($VersionCode -gt 0) {
        $content = [System.IO.File]::ReadAllText($buildGradle)
        $content = [regex]::Replace($content, '(?m)^(\\s*)versionCode \\d+$', "`$1versionCode $VersionCode", 1)
        [System.IO.File]::WriteAllText($buildGradle, $content, (New-Object System.Text.UTF8Encoding($false)))
        Write-Step "versionCode проставлен: $VersionCode"
    }

    $content = [System.IO.File]::ReadAllText($buildGradle)
    if ($content -match 'signingConfig signingConfigs\\.release') {
        Write-Step 'Release-подпись уже настроена.'
        return
    }
    $releaseBlock = @"
        release {
            storeFile file("$keystoreFull")
            storePassword "$(ConvertTo-GradleString $KeystorePassword)"
            keyAlias "$(ConvertTo-GradleString $KeyAlias)"
            keyPassword "$(ConvertTo-GradleString $KeyPassword)"
        }
"@
    $pattern = '(?m)^(\\s*)signingConfigs \\{\\s*$'
    $match = [regex]::Match($content, $pattern)
    if (-not $match.Success) { throw 'Не найден блок signingConfigs в app\\build.gradle.' }
    $insertAt = $match.Index + $match.Length
    $content = $content.Insert($insertAt, "`n" + $releaseBlock)
    $content = $content.Replace('signingConfig signingConfigs.debug', 'signingConfig signingConfigs.release')
    [System.IO.File]::WriteAllText($buildGradle, $content, (New-Object System.Text.UTF8Encoding($false)))
    Write-Step 'Настроена release-подпись (signingConfigs.release) в android/app/build.gradle.'
}

'''
if "# ---- main ----" in text and "function Set-ProductionSigning" not in text:
    text = text.replace("# ---- main ----", helpers + "# ---- main ----", 1)
    print("OK helpers")
else:
    print("WARN helpers anchor")

# --- 6. call production signing after patches ------------------------------
text = text.replace("Apply-PrebuildPatches $sdk\n", "Apply-PrebuildPatches $sdk -Production:$Production\n", 1)
sign_anchor = "Apply-PrebuildPatches $sdk -Production:$Production\n"
if sign_anchor in text and "if ($Production) { Set-ProductionSigning }" not in text:
    text = text.replace(sign_anchor, sign_anchor + "if ($Production) { Set-ProductionSigning }\n", 1)
    print("OK signing call")
else:
    print("WARN signing call")

# --- 7. build + artifact handling ------------------------------------------
old_build = '''Write-Step "Собираю $Variant APK (архитектура: $Arch) ..."
Push-Location $android
try {
    & .\\gradlew.bat ("assemble" + $Variant) "-PreactNativeArchitectures=$Arch" --no-daemon *> $logPath
    $exit = $LASTEXITCODE
    if ($exit -ne 0) {
        Write-Output "Gradle завершился с ошибкой (exit $exit). Последние строки лога:"
        Get-Content $logPath -Tail 60 -Encoding UTF8
        throw 'Сборка APK не удалась.'
    }
}
finally { Pop-Location }

$variantDir = $Variant.ToLowerInvariant()
$apk = Get-ChildItem (Join-Path $android "app\\build\\outputs\\apk\\$variantDir") -Filter *.apk -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $apk) { throw 'APK не найден в build\\outputs\\apk.' }

$dist = Join-Path $mobile 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$appJson = Get-Content (Join-Path $mobile 'app.json') -Raw | ConvertFrom-Json
$version = $appJson.expo.version
$target = Join-Path $dist "groupgame-mobile-$version-$Arch.apk"
Copy-Item $apk.FullName $target -Force

$sizeMb = [math]::Round((Get-Item $target).Length / 1MB, 1)
Write-Output ''
Write-Output "OK: APK собран ($sizeMb МБ)"
Write-Output "  $target"
Write-Output ''
Write-Output 'Установка на телефон (USB-отладка включена):'
Write-Output "  adb install -r `"$target`""
Write-Output '  adb reverse tcp:5443 tcp:5443   # чтобы APK достучался до API по https://127.0.0.1:5443'
'''
new_build = '''$gradleTasks = @()
if (-not $Production) {
    $gradleTasks = @("assemble$Variant")
}
else {
    if ($Format -in @('apk', 'both')) { $gradleTasks += "assemble$Variant" }
    if ($Format -in @('aab', 'both')) { $gradleTasks += 'bundleRelease' }
}

Write-Step "Собираю: $($gradleTasks -join ', ') (архитектура: $Arch) ..."
Push-Location $android
try {
    & .\\gradlew.bat @gradleTasks "-PreactNativeArchitectures=$Arch" --no-daemon *> $logPath
    $exit = $LASTEXITCODE
    if ($exit -ne 0) {
        Write-Output "Gradle завершился с ошибкой (exit $exit). Последние строки лога:"
        Get-Content $logPath -Tail 60 -Encoding UTF8
        throw 'Сборка мобильного артефакта не удалась.'
    }
}
finally { Pop-Location }

$dist = Join-Path $mobile 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$appJson = Get-Content (Join-Path $mobile 'app.json') -Raw | ConvertFrom-Json
$version = $appJson.expo.version
$archLabel = $Arch.Replace(',', '-')
$artifacts = @()

if ($gradleTasks -contains "assemble$Variant") {
    $variantDir = $Variant.ToLowerInvariant()
    $apk = Get-ChildItem (Join-Path $android "app\\build\\outputs\\apk\\$variantDir") -Filter *.apk -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $apk) { throw 'APK не найден в build\\outputs\\apk.' }
    $suffix = if ($Production) { 'release' } else { 'apk' }
    $target = Join-Path $dist "groupgame-mobile-$version-$archLabel-$suffix.apk"
    Copy-Item $apk.FullName $target -Force
    $artifacts += $target
}

if ($gradleTasks -contains 'bundleRelease') {
    $aab = Get-ChildItem (Join-Path $android 'app\\build\\outputs\\bundle\\release') -Filter *.aab -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $aab) { throw 'AAB не найден в build\\outputs\\bundle\\release.' }
    $target = Join-Path $dist "groupgame-mobile-$version-$archLabel-release.aab"
    Copy-Item $aab.FullName $target -Force
    $artifacts += $target
}

Write-Output ''
foreach ($artifact in $artifacts) {
    $sizeMb = [math]::Round((Get-Item $artifact).Length / 1MB, 1)
    Write-Output "OK: $([System.IO.Path]::GetFileName($artifact)) ($sizeMb МБ)"
    Write-Output "  $artifact"
}
Write-Output ''
if (-not $Production) {
    Write-Output 'Установка на телефон (USB-отладка включена):'
    Write-Output "  adb install -r `"$($artifacts[0])`""
    Write-Output '  adb reverse tcp:5443 tcp:5443   # чтобы APK достучался до API'
}
else {
    Write-Output 'Публикация Production:'
    Write-Output '  - AAB загружается в Google Play Console (внутреннее тестирование → production).'
    Write-Output '  - APK из этой сборки подписан release-ключом и годится для ручной установки/QA.'
    Write-Output '  - Перед первым релизом смените package в apps/mobile/app.json на свой bundle id,'
    Write-Output '    увеличьте versionCode и проверьте versionName (см. docs/DEPLOYMENT.md).'
}
'''
if old_build in text:
    text = text.replace(old_build, new_build, 1)
    print("OK build/artifacts")
else:
    print("WARN build block")

p.write_bytes(("\ufeff" + text.replace("\n", "\r\n")).encode("utf-8"))
print("written", p)
