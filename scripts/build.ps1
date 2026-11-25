# Builds the whole solution deterministically (single MSBuild node, no shared compilation).
# A global mutex serialises concurrent builds started by parallel agents/terminals.
param(
    [string]$Configuration = 'Debug',
    [string]$Project,
    [switch]$Restore,
    [switch]$Rebuild
)
. (Join-Path $PSScriptRoot '_env.ps1')

$root = Split-Path -Parent $PSScriptRoot
$targets = @()
if ($Project) { $targets = @($Project) } else { $targets = @((Join-Path $root 'GroupGame.sln')) }

$mutex = New-Object System.Threading.Mutex($false, 'Global\GroupGameBuildLock')
$acquired = $false
try {
    $acquired = $mutex.WaitOne([TimeSpan]::FromMinutes(15))
    if (-not $acquired) { throw 'Could not acquire the Group Game build lock within 15 minutes.' }

    $dotnetArgs = @('build', '-v', 'm', '--nologo', '-m:1', '-nr:false',
        '-p:UseSharedCompilation=false', '-p:BuildInParallel=false', '-c', $Configuration)
    if ($Rebuild) { $dotnetArgs += '-t:Rebuild' }
    if ($Restore) { $dotnetArgs += '-restore' }
    $dotnetArgs += $targets

    & dotnet @dotnetArgs
    exit $LASTEXITCODE
}
finally {
    if ($acquired) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
