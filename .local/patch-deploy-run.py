from pathlib import Path

p = Path(r"C:\Git\My\GroupGame\docs\DEPLOYMENT.md")
raw = p.read_bytes()
bom = raw[:3] == b"\xef\xbb\xbf"
text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")

start = text.index("### 3.3. Запуск")
end = text.index("### 3.4. Проверка backend")
new = r"""### 3.3. Запуск в режиме Production

**Ubuntu (production, systemd) — основной вариант:**

```bash
# 1. пользователь и каталоги
sudo useradd --system --home /opt/groupgame --shell /usr/sbin/nologin groupgame || true
sudo install -d -o groupgame -g groupgame -m 750 /opt/groupgame/api /opt/groupgame/api/wwwroot /etc/groupgame

# 2. артефакты publish (собираются на Windows/CI: -Runtime linux-x64 -SelfContained)
sudo rsync -a --delete artifacts/production/api/ /opt/groupgame/api/
sudo chown -R groupgame:groupgame /opt/groupgame/api

# 3. env-файл (PGPASSWORD/секреты/PFX — не в git!)
sudo install -o root -g groupgame -m 640 \
  deploy/groupgame-api.env.example /etc/groupgame/api.env
sudo nano /etc/groupgame/api.env      # ConnectionStrings__Default, Jwt__SigningKey, Seed__*, Cors__*

# 4. сертификат для Kestrel (PFX) — например, из Let's Encrypt
sudo openssl pkcs12 -export -out /etc/groupgame/api.pfx \
  -inkey /etc/letsencrypt/live/api.<домен>/privkey.pem \
  -in /etc/letsencrypt/live/api.<домен>/fullchain.pem \
  -passout pass:'<пароль>'
sudo chown root:groupgame /etc/groupgame/api.pfx && sudo chmod 640 /etc/groupgame/api.pfx
# затем укажите путь/пароль в Kestrel__Certificates__Default__* внутри /etc/groupgame/api.env

# 5. systemd-служба
sudo cp deploy/systemd/groupgame-api.service /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now groupgame-api
systemctl status groupgame-api --no-pager
journalctl -u groupgame-api -n 50 --no-pager

# 6. проверка
curl -k https://127.0.0.1:5443/health/ready      # 200
curl -k https://127.0.0.1:5443/                   # {"service":"Group Game API","status":"ok"}
```

Проверка конфигурации Production: `/scalar` и `/openapi/v1.json` → `404`, checkout Premium для
пользователя без подписки → `503 PAYMENT_UNAVAILABLE` (внешний провайдер ещё не выбран).

Ручной запуск для отладки (без systemd):

```bash
sudo -u groupgame env ASPNETCORE_ENVIRONMENT=Production \
  /opt/groupgame/api/GroupGame.Api --urls https://127.0.0.1:5443
```

Для framework-dependent публикации (`-SelfContained $false`) в unit замените `ExecStart` на
`/usr/bin/dotnet /opt/groupgame/api/GroupGame.Api.dll` (нужен `aspnetcore-runtime-10.0`).

**Windows (локальная проверка Production):**

```powershell
# первый запуск: применить миграции к GroupeGameBase (локальные dev-креды + временный JWT)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Production -Migrate

# обычный запуск (миграции выключены, как в проде)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Production
```

Скрипт печатает режим/базу/оплату и предупреждает об использовании локальных кредов; для реального
сервера секреты задаются только через `/etc/groupgame/api.env` (или переменные окружения службы).

**Windows-служба (если сервер на Windows):**

```powershell
New-Service -Name GroupGameApi `
  -BinaryPathName '"C:\GroupGame\api\GroupGame.Api.exe" --urls https://0.0.0.0:443' `
  -StartupType Automatic
```

"""
text = text[:start] + new + text[end:]
p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))
print("OK DEPLOYMENT 3.3 rewritten")
