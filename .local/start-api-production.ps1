Set-Location 'C:\Git\My\GroupGame'
& powershell -NoProfile -ExecutionPolicy Bypass -File 'C:\Git\My\GroupGame\scripts\run-api.ps1' -Mode Production -NoBuild 2>&1 |
    Tee-Object -FilePath 'C:\Git\My\GroupGame\.local\api-production.log'
