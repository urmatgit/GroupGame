# Собирает standalone APK мобильного клиента (apps/mobile) для установки на телефон.
#
# Запуск (из корня репозитория):
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-apk.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-apk.ps1 -ApiUrl https://192.168.1.50:5443 -Clean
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
    [switch]$NoPrebuild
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

function Write-Step([string]$Message) { Write-Output "==> $Message" }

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
    foreach ($store in $stores) {
        foreach ($cert in Get-ChildItem $store -ErrorAction SilentlyContinue) {
            if ($seen.ContainsKey($cert.Thumbprint)) { continue }
            $seen[$cert.Thumbprint] = $true
            $der = $cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert)
            [System.IO.File]::WriteAllBytes($tmp, $der)
            & $keytool -importcert -noprompt -trustcacerts -alias ("corp_" + $cert.Thumbprint) `
                -file $tmp -keystore $cacerts -storepass changeit 2>&1 | Out-Null
        }
    }
    Remove-Item $tmp -Force -ErrorAction SilentlyContinue
    Set-Content -Path $marker -Value (Get-Date).ToString('u') -Encoding ASCII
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

function Apply-PrebuildPatches([string]$Sdk) {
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
    Set-TrustDevCertificate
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

Apply-PrebuildPatches $sdk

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

Write-Step "Собираю $Variant APK (архитектура: $Arch) ..."
Push-Location $android
try {
    & .\gradlew.bat ("assemble" + $Variant) "-PreactNativeArchitectures=$Arch" --no-daemon *> $logPath
    $exit = $LASTEXITCODE
    if ($exit -ne 0) {
        Write-Output "Gradle завершился с ошибкой (exit $exit). Последние строки лога:"
        Get-Content $logPath -Tail 60 -Encoding UTF8
        throw 'Сборка APK не удалась.'
    }
}
finally { Pop-Location }

$variantDir = $Variant.ToLowerInvariant()
$apk = Get-ChildItem (Join-Path $android "app\build\outputs\apk\$variantDir") -Filter *.apk -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $apk) { throw 'APK не найден в build\outputs\apk.' }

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
