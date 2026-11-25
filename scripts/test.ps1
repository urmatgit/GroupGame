# Builds and runs the automated test suites against the local PostgreSQL instance.
# Uses `dotnet vstest` on the built assemblies instead of `dotnet test`: on this machine the
# vstest testhost cannot open a handle to its parent process inside the DSH restricted token
# (Win32 error 5), while executing the built test assembly through vstest works.
# A global mutex serialises concurrent builds/tests started by parallel agents.
param(
    [string]$Filter,
    [string]$Project,
    [switch]$Unit,
    [switch]$Integration,
    [switch]$NoBuild
)
. (Join-Path $PSScriptRoot '_env.ps1')

$root = Split-Path -Parent $PSScriptRoot

if ($Project) { $projectPath = $Project }
elseif ($Unit) { $projectPath = Join-Path $root 'tests\GroupGame.UnitTests\GroupGame.UnitTests.csproj' }
elseif ($Integration) { $projectPath = Join-Path $root 'tests\GroupGame.IntegrationTests\GroupGame.IntegrationTests.csproj' }
else { $projectPath = $null }

function Get-TestAssembly([string]$csproj) {
    $dir = Split-Path -Parent $csproj
    $name = [System.IO.Path]::GetFileNameWithoutExtension($csproj)
    return (Join-Path $dir "bin\Debug\net10.0\$name.dll")
}

$mutex = New-Object System.Threading.Mutex($false, 'Global\GroupGameBuildLock')
$acquired = $false
try {
    $acquired = $mutex.WaitOne([TimeSpan]::FromMinutes(20))
    if (-not $acquired) { throw 'Could not acquire the Group Game build lock within 20 minutes.' }

    if (-not $NoBuild) {
        $buildTarget = if ($projectPath) { $projectPath } else { Join-Path $root 'GroupGame.sln' }
        & dotnet build $buildTarget -v m --nologo -m:1 -nr:false -p:UseSharedCompilation=false -p:BuildInParallel=false
        if ($LASTEXITCODE -ne 0) {
            Write-Output 'BUILD FAILED — tests were not executed.'
            exit $LASTEXITCODE
        }
    }

    $assemblies = @()
    if ($projectPath) { $assemblies += (Get-TestAssembly $projectPath) }
    else {
        $assemblies += (Get-TestAssembly (Join-Path $root 'tests\GroupGame.UnitTests\GroupGame.UnitTests.csproj'))
        $assemblies += (Get-TestAssembly (Join-Path $root 'tests\GroupGame.IntegrationTests\GroupGame.IntegrationTests.csproj'))
    }

    $exitCode = 0
    foreach ($assembly in $assemblies) {
        if (-not (Test-Path $assembly)) { Write-Output "SKIP (not built): $assembly"; continue }
        Write-Output "=== $([System.IO.Path]::GetFileName($assembly)) ==="
        $vstestArgs = @('vstest', $assembly, '--logger:console;verbosity=normal')
        if ($Filter) { $vstestArgs += "--TestCaseFilter:$Filter" }
        & dotnet @vstestArgs
        if ($LASTEXITCODE -ne 0) { $exitCode = $LASTEXITCODE }
    }

    exit $exitCode
}
finally {
    if ($acquired) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
