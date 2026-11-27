$root = 'C:\Git\My\GroupGame'
# Прокси для внешних запросов (тайлы карты) и npm/NuGet — креды только в .local\proxy.env
$proxyFile = Join-Path $root '.local\proxy.env'
if (Test-Path $proxyFile) {
    Get-Content $proxyFile | Where-Object { $_ -match '=' -and $_ -notmatch '^\s*#' } | ForEach-Object {
        $name, $value = $_ -split '=', 2
        [Environment]::SetEnvironmentVariable($name.Trim(), $value.Trim())
    }
}
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'https://127.0.0.1:5443'
$env:DOTNET_CLI_HOME = 'C:\Git\My\GroupGame\.dotnet-home'
$env:NUGET_PACKAGES = 'C:\Git\My\GroupGame\.nuget-packages'
Set-Location 'C:\Git\My\GroupGame\src\GroupGame.Api'
& dotnet run --no-build --no-launch-profile --urls 'https://127.0.0.1:5443' *> 'C:\Git\My\GroupGame\.local\api-detached.log'