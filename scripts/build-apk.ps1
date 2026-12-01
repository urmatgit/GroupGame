# Собирает APK/AAB мобильного клиента (apps/mobile) — вручную.
#
# Запуск (из корня репозитория):
#   # Тестовая сборка для установки на телефон (debug-подпись, dev API):
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-apk.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-apk.ps1 -ApiUrl https://192.168.1.50:5443 -Clean
#
#   # PRODUCTION-сборка для публикации (release-keystore, публичный HTTPS API, без dev-сертификата):
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-apk.ps1 `
#       -Production -ApiUrl https://api.groupgame.example `
#       -KeystorePath .local\release\groupgame-release.keystore `
#       -KeystorePassword <store-pass> -KeyAlias groupgame -KeyPassword <key-pass> `
#       -VersionCode 2 -Format aab -Clean
#
# Что делает:
#   1. Проверяет/доставляет JDK 17 (Temurin) в .local\android-build\jdk17.
#   2. Добавляет корпоративные CA Windows в truststore JDK (TLS-инспекция прокси), иначе Gradle
#      не скачает дистрибутив и зависимости.
#   3. Проверяет Android SDK: platform 37, build-tools 36/37, NDK 27.1.12297006, CMake; ninja ≥ 1.12
#      (иначе качает свежий ninja — он умеет Windows-пути > 260 символов).
#   4. Укорачивает путь node_modules (junction <repo>\n\node_modules), чтобы CMake/ninja не упирались
#      в MAX_PATH на этом Windows.
#   5. Делает `expo prebuild` (если android/ нет или -Clean) и патчит сгенерированный проект:
#      версии SDK/NDK, in-process Kotlin, доверие dev-сертификату, стабильный require.resolve.
#   6. Собирает release APK (JS-бандл внутри; подпись debug-ключом — достаточно для ручной установки)
#      и кладёт в apps\mobile\dist\.
#
# Установка:
#   adb install -r apps\mobile\dist\groupgame-mobile-<version>-arm64-v8a.apk
#   adb reverse tcp:5443 tcp:5443     # телефон 127.0.0.1:5443 -> API на ПК (при ApiUrl по умолчанию)
param(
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
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_env.ps1')

$root = Split-Path -Parent $PSScriptRoot
$mobile = Join-Path $root 'apps\mobile'
$android = Join-Path $mobile 'android'
$localBuild = Join-Path $root '.local\android-build'
$jdkHome = Join-Path $localBuild 'jdk17'
$gradleHome = Join-Path $root 'gh'
$tmpDir = Join-Path $localBuild 'tmp'
$logPath = Join-Path $localBuild 'gradle-build.log'
$ndkVersion = '27.1.12297006'
$ninjaVersion = '1.12.1'

# --- Валидация production-параметров публикации -------------------------------------------
if ($Production) {
    if ($ApiUrl -notmatch '^https://') {
        throw 'Для -Production ApiUrl должен быть публичным HTTPS-адресом API (https://...).'
    }
    if ($ApiUrl -match '://(127\.0\.0\.1|localhost)([:/]|$)') {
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
    Write-Output '==> Режим: PRODUCTION (release-подпись, без доверия dev-сертификату).'
}

# Write-Host, а не Write-Output: прогресс не должен попадать в значения, которые возвращают функции.
function Write-Step([string]$Message) { Write-Host "==> $Message" }

function Get-ProxyUri {
    $file = Join-Path $root '.local\proxy.env'
    if (-not (Test-Path $file)) { return $null }
    $line = Get-Content $file -Encoding UTF8 | Where-Object { $_ -match '^HTTPS_PROXY=' } | Select-Object -First 1
    if (-not $line) { return $null }
    return [uri](($line -split '=', 2)[1])
}

function Get-ProxyCredentials([uri]$Proxy) {
    $user = ''; $pass = ''
    if ($Proxy -and $Proxy.UserInfo) {
        $parts = $Proxy.UserInfo.Split(':', 2)
        $user = [uri]::UnescapeDataString($parts[0])
        if ($parts.Length -gt 1) { $pass = [uri]::UnescapeDataString($parts[1]) }
    }
    return @{ User = $user; Password = $pass }
}

function Resolve-JdkHome {
    $existing = Get-ChildItem $jdkHome -Recurse -Filter java.exe -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -like '*\bin\java.exe' } | Select-Object -First 1
    if ($existing) { return (Split-Path (Split-Path $existing.FullName -Parent) -Parent) }

    $proxy = Get-ProxyUri
    $zip = Join-Path $localBuild 'jdk17.zip'
    New-Item -ItemType Directory -Force -Path $localBuild | Out-Null
    if (-not (Test-Path $zip)) {
        Write-Step 'Скачиваю JDK 17 (Temurin) ...'
        $args = @('-L', '--fail', '-s', '-S', '-o', $zip,
            'https://api.adoptium.net/v3/binary/latest/17/ga/windows/x64/jdk/hotspot/normal/eclipse')
        if ($proxy) { $args = @('-x', $proxy.AbsoluteUri) + $args }
        & curl.exe @args
        if ($LASTEXITCODE -ne 0) { throw 'Не удалось скачать JDK 17. Проверьте прокси в .local\proxy.env.' }
    }

    Write-Step 'Распаковываю JDK 17 ...'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path $jdkHome) { Remove-Item $jdkHome -Recurse -Force }
    [System.IO.Compression.ZipFile]::ExtractToDirectory($zip, $jdkHome)
    $existing = Get-ChildItem $jdkHome -Recurse -Filter java.exe -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -like '*\bin\java.exe' } | Select-Object -First 1
    if (-not $existing) { throw 'JDK 17 не найден после распаковки.' }
    return (Split-Path (Split-Path $existing.FullName -Parent) -Parent)
}

function Import-WindowsCaIntoJdk([string]$Jdk) {
    $marker = Join-Path $Jdk '.groupgame-ca-imported'
    if (Test-Path $marker) { return }
    $keytool = Join-Path $Jdk 'bin\keytool.exe'
    $cacerts = Join-Path $Jdk 'lib\security\cacerts'
    if (-not (Test-Path $keytool) -or -not (Test-Path $cacerts)) { return }

    Write-Step 'Импортирую корпоративные CA в truststore JDK ...'
    $stores = @('Cert:\LocalMachine\Root', 'Cert:\CurrentUser\Root', 'Cert:\LocalMachine\CA', 'Cert:\CurrentUser\CA')
    $seen = @{}
    $tmp = Join-Path $env:TEMP ("gg-ca-" + [guid]::NewGuid().ToString('N') + ".cer")
    $savedEap = $ErrorActionPreference
    # keytool пишет предупреждения в stderr; при Stop это ложно валит сборку.
    $ErrorActionPreference = 'Continue'
    try {
        foreach ($store in $stores) {
            foreach ($cert in Get-ChildItem $store -ErrorAction SilentlyContinue) {
                if ($seen.ContainsKey($cert.Thumbprint)) { continue }
                $seen[$cert.Thumbprint] = $true
                $der = $cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert)
                [System.IO.File]::WriteAllBytes($tmp, $der)
                & $keytool -importcert -noprompt -trustcacerts -alias ("corp_" + $cert.Thumbprint) `
                    -file $tmp -cacerts -storepass changeit 2>&1 | Out-Null
            }
        }
    }
    finally {
        $ErrorActionPreference = $savedEap
        Remove-Item $tmp -Force -ErrorAction SilentlyContinue
        Set-Content -Path $marker -Value (Get-Date).ToString('u') -Encoding ASCII
    }
}

function Resolve-AndroidSdk {
    $candidates = @($env:ANDROID_HOME, $env:ANDROID_SDK_ROOT, 'D:\Android\android-sdk',
        (Join-Path $env:LOCALAPPDATA 'Android\Sdk')) | Where-Object { $_ -and (Test-Path $_) }
    foreach ($candidate in $candidates) {
        $platforms = Get-ChildItem (Join-Path $candidate 'platforms') -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -like 'android-37*' }
        $buildTools = Get-ChildItem (Join-Path $candidate 'build-tools') -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -in @('36.0.0', '37.0.0') }
        $ndk = Test-Path (Join-Path $candidate "ndk\$ndkVersion")
        if ($platforms -and $buildTools -and $ndk) { return $candidate }
    }
    throw ("Android SDK не найден или неполный. Нужны: platforms\android-37 (± .0), build-tools 36/37, " +
        "ndk\$ndkVersion. Установите через Android Studio SDK Manager или задайте ANDROID_HOME.")
}

function Ensure-Ninja([string]$Sdk) {
    $cmakeDirs = Get-ChildItem (Join-Path $Sdk 'cmake') -Directory -ErrorAction SilentlyContinue
    if (-not $cmakeDirs) { Write-Output 'CMake не найден в SDK — AGP скачает сам при сборке.'; return }

    $needsUpgrade = $false
    foreach ($dir in $cmakeDirs) {
        $ninja = Join-Path $dir.FullName 'bin\ninja.exe'
        if (-not (Test-Path $ninja)) { continue }
        $versionText = (& $ninja --version 2>$null | Select-Object -First 1)
        $version = $null
        if ($versionText -match '^(\d+)\.(\d+)') {
            $version = [version]("$($Matches[1]).$($Matches[2])")
        }
        if (-not $version -or $version -lt [version]'1.12') { $needsUpgrade = $true }
    }

    $stamp = Join-Path $localBuild "ninja-$ninjaVersion.txt"
    if (-not $needsUpgrade -and (Test-Path $stamp)) { return }

    Write-Step "Обновляю ninja до $ninjaVersion (поддержка путей > 260 символов) ..."
    $proxy = Get-ProxyUri
    $zip = Join-Path $localBuild 'ninja-win.zip'
    $url = "https://github.com/ninja-build/ninja/releases/download/v$ninjaVersion/ninja-win.zip"
    $args = @('-L', '--fail', '-s', '-S', '-o', $zip, $url)
    if ($proxy) { $args = @('-x', $proxy.AbsoluteUri) + $args }
    if (-not (Test-Path $zip)) {
        & curl.exe @args
        if ($LASTEXITCODE -ne 0) { throw 'Не удалось скачать ninja.' }
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $extract = Join-Path $localBuild 'ninja-win'
    if (Test-Path $extract) { Remove-Item $extract -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $extract | Out-Null
    [System.IO.Compression.ZipFile]::ExtractToDirectory($zip, $extract)
    $newNinja = Join-Path $extract 'ninja.exe'

    foreach ($dir in $cmakeDirs) {
        $target = Join-Path $dir.FullName 'bin\ninja.exe'
        if (Test-Path (Split-Path $target -Parent)) {
            Copy-Item $target "$target.old" -Force -ErrorAction SilentlyContinue
            Copy-Item $newNinja $target -Force
        }
    }
    Set-Content -Path $stamp -Value (Get-Date).ToString('u') -Encoding ASCII
}

function Ensure-NodeModulesJunction {
    $nm = Join-Path $mobile 'node_modules'
    $short = Join-Path $root 'n\node_modules'
    if (-not (Test-Path $nm)) { throw "Не найдено $nm — выполните npm install в apps\mobile." }
    $item = Get-Item $nm -ErrorAction SilentlyContinue
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { return }

    Write-Step 'Укорачиваю путь node_modules (junction <repo>\n\node_modules) ...'
    New-Item -ItemType Directory -Force -Path (Split-Path $short -Parent) | Out-Null
    if (Test-Path $short) { Remove-Item $short -Recurse -Force }
    Move-Item $nm $short
    & cmd /c mklink /J "$nm" "$short" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось создать junction node_modules.' }
}

# expo prebuild плохо переносит node_modules-junction (обходит её как каталог и зависает),
# поэтому перед prebuild возвращаем настоящий каталог, а после — снова укорачиваем путь.
function Restore-RealNodeModules {
    $nm = Join-Path $mobile 'node_modules'
    $short = Join-Path $root 'n\node_modules'
    if (Test-Path $nm) {
        $attributes = (Get-Item $nm -ErrorAction SilentlyContinue).Attributes
        if ($attributes -band [IO.FileAttributes]::ReparsePoint) {
            & cmd /c rmdir "$nm" | Out-Null
        }
    }
    if (Test-Path $short) { Move-Item $short $nm }
    if (-not (Test-Path (Join-Path $nm 'expo\package.json'))) {
        throw "Не найдено $nm — выполните npm install в apps\mobile."
    }
}

function Write-Utf8([string]$Path, [string]$Content) {
    [System.IO.File]::WriteAllText($Path, $Content, (New-Object System.Text.UTF8Encoding($false)))
}

function Ensure-Line([string]$Path, [string]$Line) {
    $content = if (Test-Path $Path) { [System.IO.File]::ReadAllText($Path) } else { '' }
    if ($content -notmatch [regex]::Escape($Line)) {
        [System.IO.File]::AppendAllText($Path, "`r`n$Line`r`n", (New-Object System.Text.UTF8Encoding($false)))
    }
}

function Apply-PrebuildPatches([string]$Sdk, [switch]$Production) {
    # 1. gradle.properties: in-process Kotlin, без авто-скачивания SDK, версии по умолчанию.
    $gradleProps = Join-Path $android 'gradle.properties'
    Ensure-Line $gradleProps '# Group Game build settings'
    Ensure-Line $gradleProps 'kotlin.compiler.execution.strategy=in-process'
    Ensure-Line $gradleProps 'android.builder.sdkDownload=false'

    # 2. build.gradle: фиксируем SDK/NDK до применения ExpoRootProject (иначе он выберет версии,
    #    которых нет на машине, напр. NDK 28.2).
    $buildGradle = Join-Path $android 'build.gradle'
    $content = [System.IO.File]::ReadAllText($buildGradle)
    if ($content -notmatch 'groupgameSdkPinned') {
        $block = @'
// Group Game: pin SDK/NDK versions to the installed toolchain.
ext {
  groupgameSdkPinned = true
  compileSdkVersion = 37
  buildToolsVersion = "37.0.0"
  targetSdkVersion = 36
  ndkVersion = "27.1.12297006"
}

'@
        $content = $content.Replace('apply plugin: "expo-root-project"', $block + 'apply plugin: "expo-root-project"')
        Write-Utf8 $buildGradle $content
    }

    # 3. settings.gradle: node resolution через junction не должен полагаться на { paths: [file] }.
    $settings = Join-Path $android 'settings.gradle'
    $content = [System.IO.File]::ReadAllText($settings)
    $content = $content.Replace(
        "require.resolve('@react-native/gradle-plugin/package.json', { paths: [require.resolve('react-native/package.json')] })",
        "require.resolve('@react-native/gradle-plugin/package.json')")
    $content = $content.Replace(
        "require.resolve('expo-modules-autolinking/package.json', { paths: [require.resolve('expo/package.json')] })",
        "require.resolve('expo-modules-autolinking/package.json')")
    Write-Utf8 $settings $content

    # 4. local.properties: путь к SDK.
    Write-Utf8 (Join-Path $android 'local.properties') "sdk.dir=$($Sdk.Replace('\', '\\'))"

    # 5. Доверяем dev-сертификату (CN=localhost) — чтобы APK мог обращаться к локальному HTTPS API.
    if ($Production) {
        Remove-DevCertificateTrust
    }
    else {
        Set-TrustDevCertificate
    }
}

function Set-TrustDevCertificate {
    $pfx = Join-Path $root '.local\certs\groupgame-dev.pfx'
    $passwordFile = Join-Path $root '.local\certs\password.txt'
    if (-not (Test-Path $pfx) -or -not (Test-Path $passwordFile)) {
        Write-Output 'Dev-сертификат не найден (scripts\certs.ps1) — пропускаю встраивание в APK.'
        return
    }

    Add-Type -AssemblyName System.Security
    $password = (Get-Content $passwordFile -Raw).Trim()
    $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($pfx, $password)
    $der = $cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert)
    $base64 = [Convert]::ToBase64String($der)
    $pem = New-Object System.Text.StringBuilder
    [void]$pem.AppendLine('-----BEGIN CERTIFICATE-----')
    for ($i = 0; $i -lt $base64.Length; $i += 64) {
        [void]$pem.AppendLine($base64.Substring($i, [Math]::Min(64, $base64.Length - $i)))
    }
    [void]$pem.AppendLine('-----END CERTIFICATE-----')

    $rawDir = Join-Path $android 'app\src\main\res\raw'
    $xmlDir = Join-Path $android 'app\src\main\res\xml'
    New-Item -ItemType Directory -Force -Path $rawDir | Out-Null
    New-Item -ItemType Directory -Force -Path $xmlDir | Out-Null
    Write-Utf8 (Join-Path $rawDir 'groupgame_dev_cert.pem') $pem.ToString()

    $config = @'
<?xml version="1.0" encoding="utf-8"?>
<network-security-config>
    <base-config cleartextTrafficPermitted="false">
        <trust-anchors>
            <certificates src="system" />
            <certificates src="@raw/groupgame_dev_cert" />
        </trust-anchors>
    </base-config>
</network-security-config>
'@
    Write-Utf8 (Join-Path $xmlDir 'network_security_config.xml') $config

    $manifest = Join-Path $android 'app\src\main\AndroidManifest.xml'
    $content = [System.IO.File]::ReadAllText($manifest)
    if ($content -notmatch 'networkSecurityConfig') {
        $content = $content.Replace('<application ',
            '<application android:networkSecurityConfig="@xml/network_security_config" ')
        Write-Utf8 $manifest $content
    }
}

# --- Production-подпись и очистка dev-доверия ----------------------------------------------

function Remove-DevCertificateTrust {
    # В production-сборке не доверяем локальному dev-сертификату и не включаем его в APK/AAB.
    $rawDir = Join-Path $android 'app\src\main\res\raw'
    $xmlDir = Join-Path $android 'app\src\main\res\xml'
    $pem = Join-Path $rawDir 'groupgame_dev_cert.pem'
    $config = Join-Path $xmlDir 'network_security_config.xml'
    if (Test-Path $pem) { Remove-Item $pem -Force }
    if (Test-Path $config) { Remove-Item $config -Force }
    $manifest = Join-Path $android 'app\src\main\AndroidManifest.xml'
    if (Test-Path $manifest) {
        $content = [System.IO.File]::ReadAllText($manifest)
        $content = $content.Replace(' android:networkSecurityConfig="@xml/network_security_config"', '')
        [System.IO.File]::WriteAllText($manifest, $content, (New-Object System.Text.UTF8Encoding($false)))
    }
}

function ConvertTo-GradleString([string]$Value) {
    return $Value.Replace('\', '\\').Replace('"', '\"').Replace('$', '\$')
}

function Set-ProductionSigning {
    $buildGradle = Join-Path $android 'app\build.gradle'
    if (-not (Test-Path $buildGradle)) { throw 'app\build.gradle не найден после prebuild.' }
    $keystoreFull = (Resolve-Path $KeystorePath).Path.Replace('\', '/')
    if ($VersionCode -gt 0) {
        $content = [System.IO.File]::ReadAllText($buildGradle)
        $content = [regex]::Replace($content, '(?m)^(\s*)versionCode \d+$', "`$1versionCode $VersionCode", 1)
        [System.IO.File]::WriteAllText($buildGradle, $content, (New-Object System.Text.UTF8Encoding($false)))
        Write-Step "versionCode проставлен: $VersionCode"
    }

    $content = [System.IO.File]::ReadAllText($buildGradle)
    if ($content -match 'signingConfig signingConfigs\.release') {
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
    $pattern = '(?m)^(\s*)signingConfigs \{\s*$'
    $match = [regex]::Match($content, $pattern)
    if (-not $match.Success) { throw 'Не найден блок signingConfigs в app\build.gradle.' }
    $insertAt = $match.Index + $match.Length
    $content = $content.Insert($insertAt, "`n" + $releaseBlock)
    $content = $content.Replace('signingConfig signingConfigs.debug', 'signingConfig signingConfigs.release')
    [System.IO.File]::WriteAllText($buildGradle, $content, (New-Object System.Text.UTF8Encoding($false)))
    Write-Step 'Настроена release-подпись (signingConfigs.release) в android/app/build.gradle.'
}

# ---- main ----
$jdk = Resolve-JdkHome
Import-WindowsCaIntoJdk $jdk
$sdk = Resolve-AndroidSdk
Ensure-Ninja $sdk
Write-Step "JDK: $jdk"
Write-Step "Android SDK: $sdk"
Write-Step "API URL для APK: $ApiUrl"

$proxy = Get-ProxyUri
$credentials = Get-ProxyCredentials $proxy

if ($Clean -and (Test-Path $android)) {
    Write-Step 'Удаляю android/ (-Clean) ...'
    Remove-Item $android -Recurse -Force
}

$needsPrebuild = -not $NoPrebuild -and (-not (Test-Path (Join-Path $android 'gradlew.bat')))
if ($needsPrebuild) {
    Restore-RealNodeModules
    Write-Step 'Генерирую Android-проект (expo prebuild) ...'
    Push-Location $mobile
    try {
        & npx expo prebuild --platform android --no-install
        if ($LASTEXITCODE -ne 0) { throw 'expo prebuild завершился с ошибкой.' }
    }
    finally { Pop-Location }
}

if (-not (Test-Path (Join-Path $android 'gradlew.bat'))) {
    throw 'Не найден android\gradlew.bat — запустите с -Clean.'
}

Ensure-NodeModulesJunction

Apply-PrebuildPatches $sdk -Production:$Production
if ($Production) { Set-ProductionSigning }

New-Item -ItemType Directory -Force -Path $gradleHome | Out-Null
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null
$env:JAVA_HOME = $jdk
$env:ANDROID_HOME = $sdk
$env:ANDROID_SDK_ROOT = $sdk
$env:ANDROID_NDK_HOME = Join-Path $sdk "ndk\$ndkVersion"
$env:PATH = "$(Join-Path $jdk 'bin');$(Join-Path $sdk 'platform-tools');$env:PATH"
$env:EXPO_PUBLIC_API_URL = $ApiUrl
$env:GRADLE_USER_HOME = $gradleHome
$env:TMP = $tmpDir
$env:TEMP = $tmpDir
$env:TMPDIR = $tmpDir
if ($proxy) {
    $env:GRADLE_OPTS = "-Dhttps.proxyHost=$($proxy.Host) -Dhttps.proxyPort=$($proxy.Port) " +
        "-Dhttps.proxyUser=$($credentials.User) -Dhttps.proxyPassword=$($credentials.Password) " +
        "-Dhttp.proxyHost=$($proxy.Host) -Dhttp.proxyPort=$($proxy.Port) " +
        "-Dhttp.proxyUser=$($credentials.User) -Dhttp.proxyPassword=$($credentials.Password)"
}

$gradleTasks = @()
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
    # native stderr от Gradle (deprecation notes) при ErrorActionPreference=Stop
    # PowerShell 5.1 превращает в terminating error — ослабляем только на время вызова.
    $savedEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & .\gradlew.bat @gradleTasks "-PreactNativeArchitectures=$Arch" --no-daemon *> $logPath
    }
    finally {
        $ErrorActionPreference = $savedEap
    }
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
    $apk = Get-ChildItem (Join-Path $android "app\build\outputs\apk\$variantDir") -Filter *.apk -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $apk) { throw 'APK не найден в build\outputs\apk.' }
    $suffix = if ($Production) { 'release' } else { 'apk' }
    $target = Join-Path $dist "groupgame-mobile-$version-$archLabel-$suffix.apk"
    Copy-Item $apk.FullName $target -Force
    $artifacts += $target
}

if ($gradleTasks -contains 'bundleRelease') {
    $aab = Get-ChildItem (Join-Path $android 'app\build\outputs\bundle\release') -Filter *.aab -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $aab) { throw 'AAB не найден в build\outputs\bundle\release.' }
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

# Возвращаем node_modules в обычный каталог, иначе dev-серверы (Expo web 8081/8082,
# `expo prebuild`) плохо работают с junction — сборка APK больше в нём не нуждается.
try {
    Restore-RealNodeModules
    Write-Output ''
    Write-Output 'node_modules возвращён в apps\mobile\node_modules (dev-серверы снова работают).'
}
catch {
    Write-Output "ВНИМАНИЕ: не удалось вернуть node_modules из короткого пути: $($_.Exception.Message)"
}
