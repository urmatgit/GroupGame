Set-Location 'C:\Git\My\GroupGame\apps\admin-web'
$env:npm_config_cache='C:\Git\My\GroupGame\.local\npm-cache'
& 'C:\Program Files\nodejs\npm.cmd' run dev -- --host 127.0.0.1 --port 5173 *> 'C:\Git\My\GroupGame\.local\admin-web.log'
