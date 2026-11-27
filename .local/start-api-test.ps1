$env:RateLimiting__Enabled = 'false'
Set-Location 'C:\Git\My\GroupGame'
& powershell -NoProfile -ExecutionPolicy Bypass -File 'C:\Git\My\GroupGame\scripts\run-api.ps1' -Mode Test -Port 5444 -NoBuild 2>&1 |
    Tee-Object -FilePath 'C:\Git\My\GroupGame\.local\api-test.log'
