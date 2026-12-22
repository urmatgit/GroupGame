# Развёртывание Group Game: Test и Production на одном VPS

Пошаговая инструкция для **Ubuntu 26.04 LTS** на **VPS aeza.net**, когда обычный SSH на
порт 22 сейчас недоступен. Разворачиваются **два независимых контура** на одном сервере:

| Контур | Режим API | База данных | Оплата | Демо-данные | API (loopback) | Домен web | Домен API |
|---|---|---|---|---|---|---|---|
| **Production** | `Production` | `GroupeGameBase` | `Disabled` (внешний провайдер ещё не выбран) | нет | `127.0.0.1:5443` | `app.example.com` | `api.example.com` |
| **Test** | `Test` | `GroupeGameBaseTest` | `Simulated` | да | `127.0.0.1:5444` | `test.example.com` | `test-api.example.com` |

Замените `example.com` на свой домен, `<IP>` — на публичный IPv4 VPS. В командах ниже
`example.com` — это пример; перед вставкой сделайте замену на свой домен (например,
`yourdomain.tld`).

> **Если корпоративная политика запрещает SSH** (исходящие SSH/SCP), не выполняйте раздел 1
> и используйте инструкцию без SSH: [`DEPLOYMENT_NO_SSH_AEZA.md`](DEPLOYMENT_NO_SSH_AEZA.md).

> **Главное правило:** Test и Production используют **разные БД, разные JWT-ключи, разные порты,
> разные каталоги и разные env-файлы**. Нельзя запускать Test с production-строкой подключения —
> в Test включён `Database:AutoMigrate=true`, и он может изменить production-схему/данные.

**Короткая последовательность:** консоль Aeza → SSH на 2222 → пакеты → DNS → TLS →
две БД → сборка артефактов на Windows → загрузка → env/systemd → nginx → efbundle + bootstrap
Production → smoke-проверка.

Рекомендуемый VPS для двух контуров: **4 vCPU / 8 ГБ RAM / 80 ГБ NVMe**, Ubuntu 26.04 x86_64,
IPv4, снапшоты. Минимум для теста/малого Production — 2 vCPU / 4 ГБ / 80 ГБ.

---

## 0. Что будет установлено

- `nginx` — TLS, статика двух web-приложений, reverse-proxy.
- `PostgreSQL` — локально, две БД и две роли.
- Два self-contained процесса `GroupGame.Api` под systemd:
  - `groupgame-prod-api` → порт 5443;
  - `groupgame-test-api` → порт 5444.
- `certbot` — Let's Encrypt для четырёх доменов.
- Артефакты API и web собираются **на Windows** и загружаются на VPS; .NET SDK/runtime на сервере
  не нужен (публикация `linux-x64 self-contained`).
- Наружу открыты только **SSH (2222), 80, 443**. Порты 5443/5444 и PostgreSQL доступны только
  с loopback.

---

## 1. Первый вход без SSH на порт 22

Если `ssh root@<IP>` и `ssh <IP>` дают timeout/refused, используйте **веб-консоль Aeza**:

1. Войдите в панель **aeza.net**.
2. Откройте свой сервер → **Консоль / VNC / Web Terminal** (название зависит от панели).
3. Авторизуйтесь как `root` (пароль — из письма/панели; если неизвестен, смените root-пароль
   через панель Aeza).
4. Не закрывайте консоль, пока не проверите новый SSH-доступ.

### 1.1. Создать пользователя и включить SSH на 2222

Выполните в консоли Aeza (можно копировать блоком):

```bash
# обновление и SSH
apt-get update
apt-get install -y openssh-server ufw sudo

# отдельный пользователь для деплоя
adduser groupgame
usermod -aG sudo groupgame

# каталог для SSH-ключа
install -d -m 700 -o groupgame -g groupgame /home/groupgame/.ssh

# необязательно: вставьте свой публичный ключ
# nano /home/groupgame/.ssh/authorized_keys
# chown groupgame:groupgame /home/groupgame/.ssh/authorized_keys
# chmod 600 /home/groupgame/.ssh/authorized_keys

# SSH на нестандартном порту 2222, root-логин выключаем
cat >/etc/ssh/sshd_config.d/99-groupgame.conf <<'EOF'
Port 2222
PermitRootLogin no
PubkeyAuthentication yes
PasswordAuthentication yes
EOF

sshd -t
systemctl enable --now ssh
systemctl restart ssh

# firewall: сначала SSH, потом 80/443
ufw allow 2222/tcp
ufw allow 80/tcp
ufw allow 443/tcp
ufw --force enable

# проверка, что sshd слушает 2222
ss -lntp | grep 2222
```

5. В панели Aeza откройте **Firewall / Security Group** и разрешите входящие TCP **2222, 80, 443**
   (если у провайдера есть отдельный firewall — правила нужны и там, и в `ufw`).
6. С Windows проверьте:

```powershell
ssh -p 2222 groupgame@<IP>
```

Пока SSH-ключ не проверен, `PasswordAuthentication yes` можно оставить. После успешного входа
по ключу желательно выключить пароль:

```bash
sudo sed -i 's/^PasswordAuthentication yes/PasswordAuthentication no/' /etc/ssh/sshd_config.d/99-groupgame.conf
sudo sshd -t && sudo systemctl restart ssh
```

> Если 2222 тоже недоступен снаружи — это блокировка firewall провайдера. Откройте порт в панели
> Aeza. Если панель не позволяет, временно работайте через консоль Aeza и обратитесь в поддержку
> провайдера. Не оставляйте root-пароль и SSH на 22 открытыми «на время».

### 1.2. Если SSH был, но перестал работать

Проверьте в консоли Aeza:

```bash
systemctl status ssh --no-pager
ss -lntp | grep -E ':22|:2222'
sudo ufw status verbose
```

- **Timeout** снаружи — обычно внешний firewall Aeza или `ufw`.
- **Connection refused** — sshd не слушает порт (не запущен/другой `Port`).
- Если провайдер дал только консоль и не даёт открыть 2222 — выполните первичную настройку через
  консоль, а артефакты загрузите после открытия SSH. Без SSH загружать большие папки вручную
  неудобно, поэтому открытие 2222 — обязательный шаг.

---

## 2. Базовая настройка Ubuntu 26.04

Подключитесь уже по SSH:

```bash
ssh -p 2222 groupgame@<IP>
```

### 2.1. Пакеты, время, swap

```bash
sudo apt-get update
sudo apt-get -y upgrade

# базовые пакеты
sudo apt-get install -y \
  curl wget git rsync unzip ca-certificates openssl \
  nginx postgresql postgresql-contrib \
  certbot python3-certbot-nginx \
  ufw fail2ban

# время и swap (2–4 ГБ; для 4/8 ГБ достаточно 4 ГБ swap)
sudo timedatectl set-timezone UTC

if ! swapon --show | grep -q /swapfile; then
  sudo fallocate -l 4G /swapfile
  sudo chmod 600 /swapfile
  sudo mkswap /swapfile
  sudo swapon /swapfile
  echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab
fi

free -h
```

### 2.2. Проверить, что наружу не смотрят лишние порты

```bash
sudo ss -lntp
```

Ожидаемо: `2222` (sshd), `80/443` (nginx), `5432` (PostgreSQL только на `127.0.0.1`).
Порты `5443/5444` не должны быть видны снаружи — Kestrel слушает loopback.

### 2.3. Проверить firewall

```bash
sudo ufw status verbose
```

Должно быть разрешено: `2222/tcp`, `80/tcp`, `443/tcp`. PostgreSQL и Kestrel наружу не открываем.

---

## 3. DNS и TLS

### 3.1. DNS

Создайте у регистратора домена четыре A-записи на `<IP>`:

| Имя | Назначение |
|---|---|
| `app.example.com` | Production web |
| `api.example.com` | Production API |
| `test.example.com` | Test web |
| `test-api.example.com` | Test API |

Проверка:

```bash
dig +short app.example.com
dig +short api.example.com
dig +short test.example.com
dig +short test-api.example.com
```

Все четыре должны вернуть `<IP>`. TLS-сертификаты без DNS не выпустятся.

### 3.2. Временный HTTP-конфиг для ACME

Удалите дефолтный сайт и создайте заглушку для проверки домена:

```bash
sudo rm -f /etc/nginx/sites-enabled/default
sudo mkdir -p /var/www/certbot

sudo tee /etc/nginx/sites-available/groupgame-acme >/dev/null <<'EOF'
server {
    listen 80 default_server;
    listen [::]:80 default_server;
    server_name _;
    location /.well-known/acme-challenge/ { root /var/www/certbot; }
}
EOF

sudo ln -sf /etc/nginx/sites-available/groupgame-acme /etc/nginx/sites-enabled/groupgame-acme
sudo nginx -t
sudo systemctl reload nginx
```

### 3.3. Выпуск сертификатов

Четыре отдельных сертификата (так проще обновлять и указывать пути):

```bash
sudo certbot certonly --webroot -w /var/www/certbot \
  -d app.example.com --agree-tos -m admin@example.com --no-eff-email

sudo certbot certonly --webroot -w /var/www/certbot \
  -d api.example.com --agree-tos -m admin@example.com --no-eff-email

sudo certbot certonly --webroot -w /var/www/certbot \
  -d test.example.com --agree-tos -m admin@example.com --no-eff-email

sudo certbot certonly --webroot -w /var/www/certbot \
  -d test-api.example.com --agree-tos -m admin@example.com --no-eff-email

# после обновления сертификатов перезагружать nginx
sudo mkdir -p /etc/letsencrypt/renewal-hooks/deploy
sudo tee /etc/letsencrypt/renewal-hooks/deploy/reload-nginx.sh >/dev/null <<'EOF'
#!/bin/sh
systemctl reload nginx
EOF
sudo chmod +x /etc/letsencrypt/renewal-hooks/deploy/reload-nginx.sh

sudo certbot renew --dry-run
```

Сертификаты появятся в `/etc/letsencrypt/live/<домен>/`.

---

## 4. PostgreSQL: две независимые БД

```bash
sudo -u postgres psql <<'SQL'
CREATE ROLE groupgame_prod LOGIN PASSWORD 'CHANGE_ME_PROD_DB_PASSWORD';
CREATE ROLE groupgame_test LOGIN PASSWORD 'CHANGE_ME_TEST_DB_PASSWORD';

CREATE DATABASE "GroupeGameBase" OWNER groupgame_prod;
CREATE DATABASE "GroupeGameBaseTest" OWNER groupgame_test;

\c "GroupeGameBase"
CREATE EXTENSION IF NOT EXISTS pgcrypto;

\c "GroupeGameBaseTest"
CREATE EXTENSION IF NOT EXISTS pgcrypto;
SQL
```

Проверка:

```bash
sudo -u postgres psql -c '\l "GroupeGameBase*"'
sudo -u postgres psql -d "GroupeGameBase" -c 'SELECT current_database(), current_user;'
```

Строки подключения (пароли замените):

```text
Production:
Host=127.0.0.1;Port=5432;Database=GroupeGameBase;Username=groupgame_prod;Password=...;Application Name=GroupGame.Production

Test:
Host=127.0.0.1;Port=5432;Database=GroupeGameBaseTest;Username=groupgame_test;Password=...;Application Name=GroupGame.Test
```

`pg_hba.conf` по умолчанию допускает `local`/loopback. Не включайте `listen_addresses='*'` и не
открывайте 5432 в firewall.

---

## 5. Сборка артефактов на Windows

Все команды — **из корня репозитория GroupGame** в PowerShell. API не должен быть запущен,
иначе добавьте `-ForceStopApi`.

### 5.1. Production

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish-production.ps1 `
  -ApiBaseUrl https://api.example.com `
  -OutputDir artifacts\prod `
  -ReadyToRun `
  -ForceStopApi
```

Получится:

- `artifacts\prod\api` — self-contained `GroupGame.Api` для linux-x64;
- `artifacts\prod\web` — SPA с `VITE_API_BASE_URL=https://api.example.com`.

### 5.2. Test

Тот же API-бинарник, но web собирается с тестовым API-адресом; runtime-режим задаётся
`ASPNETCORE_ENVIRONMENT=Test` в env-файле:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish-production.ps1 `
  -ApiBaseUrl https://test-api.example.com `
  -OutputDir artifacts\test `
  -ReadyToRun `
  -ForceStopApi
```

Получится `artifacts\test\api` и `artifacts\test\web`.

> Скрипт проверяет `appsettings.Production.json` (оплата не `Simulated`, `AutoMigrate=false`).
> Это нормально: в Test режим и оплата переопределяются env-файлом
> `ASPNETCORE_ENVIRONMENT=Test`, `Payments__Provider=Simulated`, отдельной БД.

### 5.3. Bundle миграций для Production

На сервере нет .NET SDK, поэтому миграции применяются отдельным исполняемым bundle:

```powershell
# если dotnet-ef не установлен:
dotnet tool install --global dotnet-ef --version 10.*

dotnet ef migrations bundle `
  -p src\GroupGame.Infrastructure `
  -s src\GroupGame.Api `
  --configuration Release -r linux-x64 --self-contained `
  -o artifacts\prod\efbundle
```

`efbundle` — исполняемый файл, его нужно загрузить на сервер рядом с prod API.

---

## 6. Каталоги, сервисные файлы и секреты на VPS

### 6.1. Пользователь и каталоги

```bash
sudo useradd --system --home /opt/groupgame --shell /usr/sbin/nologin groupgame 2>/dev/null || true

sudo install -d -o groupgame -g groupgame -m 750 \
  /opt/groupgame/prod/api \
  /opt/groupgame/prod/api/wwwroot \
  /opt/groupgame/prod/api/.local \
  /opt/groupgame/test/api \
  /opt/groupgame/test/api/wwwroot \
  /opt/groupgame/test/api/.local \
  /opt/groupgame/prod/web \
  /opt/groupgame/test/web \
  /opt/groupgame/deploy \
  /etc/groupgame
```

### 6.2. Загрузка артефактов с Windows

С Windows (PowerShell, OpenSSH):

```powershell
# папки API и web
scp -P 2222 -r artifacts\prod\api groupgame@<IP>:/tmp/groupgame-prod-api
scp -P 2222 -r artifacts\prod\web groupgame@<IP>:/tmp/groupgame-prod-web
scp -P 2222 -r artifacts\test\api groupgame@<IP>:/tmp/groupgame-test-api
scp -P 2222 -r artifacts\test\web groupgame@<IP>:/tmp/groupgame-test-web
scp -P 2222 artifacts\prod\efbundle groupgame@<IP>:/tmp/efbundle

# шаблоны deploy/ (systemd, nginx, env) — из репозитория
scp -P 2222 -r deploy groupgame@<IP>:/tmp/
```

На сервере разложить:

```bash
sudo rsync -a --delete --exclude 'wwwroot/uploads/' /tmp/groupgame-prod-api/ /opt/groupgame/prod/api/
sudo rsync -a --delete /tmp/groupgame-prod-web/ /opt/groupgame/prod/web/

sudo rsync -a --delete --exclude 'wwwroot/uploads/' /tmp/groupgame-test-api/ /opt/groupgame/test/api/
sudo rsync -a --delete /tmp/groupgame-test-web/ /opt/groupgame/test/web/

sudo install -m 755 /tmp/efbundle /opt/groupgame/prod/efbundle

sudo cp -r /tmp/deploy/* /opt/groupgame/deploy/

sudo chown -R groupgame:groupgame /opt/groupgame/prod/api /opt/groupgame/test/api
sudo chown -R groupgame:www-data /opt/groupgame/prod/web /opt/groupgame/test/web
sudo chown -R groupgame:groupgame /opt/groupgame/deploy

# web должен читаться nginx
sudo chmod -R g+rX /opt/groupgame/prod/web /opt/groupgame/test/web
chmod +x /opt/groupgame/prod/api/GroupGame.Api /opt/groupgame/test/api/GroupGame.Api 2>/dev/null || true
```

> **Важно:** `--delete` при обновлении API не должен удалять загруженные пользователями файлы.
> Поэтому везде указан `--exclude 'wwwroot/uploads/'`. Сделайте отдельный бэкап `wwwroot/uploads`.

### 6.3. Env-файлы

```bash
sudo install -o root -g groupgame -m 640 \
  /opt/groupgame/deploy/groupgame-prod-api.env.example /etc/groupgame/prod-api.env
sudo install -o root -g groupgame -m 640 \
  /opt/groupgame/deploy/groupgame-test-api.env.example /etc/groupgame/test-api.env

sudo nano /etc/groupgame/prod-api.env
sudo nano /etc/groupgame/test-api.env
```

Обязательно замените:

- пароли БД;
- `Jwt__SigningKey` — разные и ≥32 символов;
- `Seed__AdminPassword`;
- `Cors__AllowedOrigins__0` (Production — `https://app.example.com`, Test — `https://test.example.com`);
- пароли PFX (`Kestrel__Certificates__Default__Password`).

Проверьте, что Test-файл указывает **только** `GroupeGameBaseTest`, а Production — только
`GroupeGameBase`:

```bash
sudo grep -E 'ASPNETCORE_ENVIRONMENT|ConnectionStrings__Default|Payments__Provider|ASPNETCORE_URLS' \
  /etc/groupgame/prod-api.env /etc/groupgame/test-api.env
```

### 6.4. Внутренний PFX для Kestrel

Наружу TLS терминирует nginx. Kestrel работает по HTTPS только на loopback; для него достаточно
самоподписанного сертификата (не нужно обновлять каждые 90 дней). Сделайте два отдельных PFX:

```bash
cd /etc/groupgame

sudo openssl req -x509 -nodes -newkey rsa:2048 -days 3650 \
  -subj "/CN=127.0.0.1" \
  -keyout prod-api.key -out prod-api.crt

sudo openssl pkcs12 -export -out prod-api.pfx \
  -inkey prod-api.key -in prod-api.crt \
  -passout pass:'CHANGE_ME_PROD_PFX_PASSWORD'

sudo openssl req -x509 -nodes -newkey rsa:2048 -days 3650 \
  -subj "/CN=127.0.0.1" \
  -keyout test-api.key -out test-api.crt

sudo openssl pkcs12 -export -out test-api.pfx \
  -inkey test-api.key -in test-api.crt \
  -passout pass:'CHANGE_ME_TEST_PFX_PASSWORD'

sudo chown root:groupgame prod-api.pfx test-api.pfx
sudo chmod 640 prod-api.pfx test-api.pfx
```

В env-файлах пути уже указаны: `/etc/groupgame/prod-api.pfx` и `/etc/groupgame/test-api.pfx`.

### 6.5. systemd

```bash
sudo cp /opt/groupgame/deploy/systemd/groupgame-prod-api.service /etc/systemd/system/
sudo cp /opt/groupgame/deploy/systemd/groupgame-test-api.service /etc/systemd/system/

sudo systemctl daemon-reload
sudo systemctl enable groupgame-prod-api groupgame-test-api
```

Пока **не запускайте** Production: сначала миграции. Test можно запустить — он применит миграции
автоматически (`Database__AutoMigrate=true`).

```bash
sudo systemctl start groupgame-test-api
sudo systemctl status groupgame-test-api --no-pager
sudo journalctl -u groupgame-test-api -n 80 --no-pager
```

---

## 7. Nginx: два контура

### 7.1. Установить конфиги

Перед этим должны быть выпущены сертификаты (раздел 3) и заменены домены в шаблонах:

```bash
sudo cp /opt/groupgame/deploy/nginx/groupgame-prod.conf /etc/nginx/sites-available/groupgame-prod
sudo cp /opt/groupgame/deploy/nginx/groupgame-test.conf /etc/nginx/sites-available/groupgame-test

sudo sed -i 's/example\.com/yourdomain.tld/g' /etc/nginx/sites-available/groupgame-prod
sudo sed -i 's/example\.com/yourdomain.tld/g' /etc/nginx/sites-available/groupgame-test

sudo ln -sf /etc/nginx/sites-available/groupgame-prod /etc/nginx/sites-enabled/groupgame-prod
sudo ln -sf /etc/nginx/sites-available/groupgame-test /etc/nginx/sites-enabled/groupgame-test

sudo nginx -t
sudo systemctl reload nginx
```

Шаблоны находятся в:

- [`deploy/nginx/groupgame-prod.conf`](../deploy/nginx/groupgame-prod.conf)
- [`deploy/nginx/groupgame-test.conf`](../deploy/nginx/groupgame-test.conf)

Они уже содержат:

- HTTPS и HSTS;
- reverse-proxy API (`api` → 5443, `test-api` → 5444);
- статику SPA с fallback на `index.html`;
- кэш `/assets/`;
- прокси `/uploads/` к API;
- `client_max_body_size 10m` для фото площадок.

### 7.2. Ограничить доступ к Test (рекомендуется)

Test использует демо-каталог и симулятор оплаты; известные демо-пароли не отдаются и ротируются
при старте. Если тестовый контур не должен быть публичным,
добавьте в `server`-блоки test-конфига ограничение по IP/VPN или basic auth. Например:

```nginx
allow 203.0.113.10;   # ваш офис/дом
deny all;
```

Для мобильного тестирования с телефона это неудобно — тогда оставьте Test публичным, но не
используйте в нём реальные персональные данные и не публикуйте ссылку.

### 7.3. Обновление сертификатов

Certbot уже настроен на webroot; проверьте автоматическое обновление:

```bash
sudo systemctl list-timers | grep certbot
sudo certbot renew --dry-run
```

После обновления сертификатов nginx перезагружается штатным hook'ом certbot. Kestrel использует
внутренний self-signed PFX и в обновлении не нуждается.

---

## 8. Миграции и первый запуск

### 8.1. Test

Test-сервис уже запущен в разделе 6.5. Он:

- применил миграции к `GroupeGameBaseTest`;
- создал демо-каталог Test; известные демо-пароли ротируются при старте, администратор — из `Seed__*`;
- использует `Simulated`-оплату.

Проверка:

```bash
curl -k https://127.0.0.1:5444/health/ready
curl -k https://127.0.0.1:5444/api/system/info
```

В ответе `/api/system/info` для Test должно быть `"environment":"Test"` и
`"demoAccessEnabled": false`, `demoAccounts: []` — пароли через API не отдаются. Пароль тестового
администратора хранится на сервере в `/root/groupgame-test-credentials.txt` (chmod 600).

### 8.2. Production — миграции

Production `Database:AutoMigrate=false`; примените bundle до первого старта:

```bash
sudo systemctl stop groupgame-prod-api 2>/dev/null || true

sudo -u groupgame env \
  ASPNETCORE_ENVIRONMENT=Production \
  ConnectionStrings__Default='Host=127.0.0.1;Port=5432;Database=GroupeGameBase;Username=groupgame_prod;Password=CHANGE_ME_PROD_DB_PASSWORD;Application Name=GroupGame.Production' \
  /opt/groupgame/prod/efbundle
```

Если efbundle не используется, можно применить миграции с машины разработчика через SSH-туннель
к PostgreSQL (не открывая 5432 наружу).

### 8.3. Production — первичный bootstrap справочников и администратора

Важная особенность текущей версии: `DatabaseInitializer` выполняет и миграции, и seed **только при
`Database:AutoMigrate=true`**. Если оставить `false` с самого первого запуска, схема применится
efbundle-ом, но справочники (роли, города, виды спорта, категории «Пикник/Встречи») и первый
администратор не создадутся.

Сделайте **однократный bootstrap**:

```bash
# временно разрешаем инициализатору выполнить seed (миграции уже применены)
sudo sed -i 's/^Database__AutoMigrate=false$/Database__AutoMigrate=true/' /etc/groupgame/prod-api.env

sudo systemctl start groupgame-prod-api
sleep 5
sudo systemctl status groupgame-prod-api --no-pager
sudo journalctl -u groupgame-prod-api -n 100 --no-pager

# проверьте, что API поднялся и админ/справочники созданы:
curl -k -i https://127.0.0.1:5443/health/ready

# СРАЗУ верните строгий production-режим
sudo sed -i 's/^Database__AutoMigrate=true$/Database__AutoMigrate=false/' /etc/groupgame/prod-api.env
sudo systemctl restart groupgame-prod-api
sudo systemctl status groupgame-prod-api --no-pager
```

После bootstrap:

- первый администратор — из `Seed__AdminEmail` / `Seed__AdminPassword`;
- в БД есть базовые справочники и категории;
- `Database__AutoMigrate` снова `false`, дальнейшие миграции — только efbundle.

Пароль администратора смените после первого входа.

---

## 9. Проверка обоих контуров

### 9.1. API напрямую (loopback)

```bash
curl -k -i https://127.0.0.1:5443/health/ready   # Production, 200
curl -k -i https://127.0.0.1:5444/health/ready   # Test, 200
```

### 9.2. Через nginx

```bash
curl -i https://api.example.com/health/ready
curl -i https://test-api.example.com/health/ready

curl -I https://app.example.com/
curl -I https://test.example.com/
```

### 9.3. Режимы и демо-данные

```bash
# Production: environment=Production, demoAccessEnabled=false
curl -s https://api.example.com/api/system/info

# Test: environment=Test, demoAccessEnabled=false, demoAccounts=[]
curl -s https://test-api.example.com/api/system/info
```

Веб: открыть `https://app.example.com` и `https://test.example.com`; проверить вход, каталог,
создание игры, загрузку фото площадки, галерею, участников.

### 9.4. CORS

В DevTools браузера не должно быть ошибок CORS. Origin Production — `https://app.example.com`,
Test — `https://test.example.com`; они должны быть в `Cors__AllowedOrigins__0` соответствующего
env-файла. После изменения env:

```bash
sudo systemctl restart groupgame-prod-api groupgame-test-api
```

### 9.5. Оплата

- Test: checkout Premium должен работать через `Simulated`.
- Production: пока `Payments__Provider=Disabled`, checkout возвращает управляемую
  `503 PAYMENT_UNAVAILABLE`; подписку активирует администратор вручную. `Simulated` в Production
  запрещён — API не стартует.

---

## 10. Обновления, бэкапы, откат

### 10.1. Бэкапы

Обязательно до каждого обновления:

```bash
sudo -u postgres pg_dump -Fc "GroupeGameBase" \
  -f /var/backups/groupgame/GroupeGameBase-$(date +%Y%m%d-%H%M).dump

sudo tar czf /var/backups/groupgame/uploads-$(date +%Y%m%d-%H%M).tar.gz \
  -C /opt/groupgame/prod/api/wwwroot uploads
```

Хранить копии **вне VPS** (S3/другой сервер) и периодически проверять восстановление.
Ежедневный бэкап можно повесить на существующие шаблоны:

- `deploy/systemd/groupgame-db-backup.service` + `.timer`;
- `deploy/groupgame-db.env.example` → `/etc/groupgame/db-maintenance.env`
  (`GROUPGAME_PG_USER=groupgame_prod`, `GROUPGAME_DB=GroupeGameBase`).

Не включайте автоматический `db-sync` Production → Test на этом же сервере без понимания, что
тестовая БД будет перезаписана.

### 10.2. Обновление Production

```bash
# 1. бэкап БД и uploads
# 2. остановить сервис
sudo systemctl stop groupgame-prod-api

# 3. новые артефакты (scp/rsync с Windows)
sudo rsync -a --delete --exclude 'wwwroot/uploads/' /tmp/groupgame-prod-api/ /opt/groupgame/prod/api/
sudo rsync -a --delete /tmp/groupgame-prod-web/ /opt/groupgame/prod/web/

# 4. миграции
sudo -u groupgame env \
  ASPNETCORE_ENVIRONMENT=Production \
  ConnectionStrings__Default='...GroupeGameBase...' \
  /opt/groupgame/prod/efbundle

# 5. права и запуск
sudo chown -R groupgame:groupgame /opt/groupgame/prod/api
sudo chown -R groupgame:www-data /opt/groupgame/prod/web
sudo chmod -R g+rX /opt/groupgame/prod/web
sudo systemctl start groupgame-prod-api

# 6. проверка
curl -k https://127.0.0.1:5443/health/ready
```

Перед обновлением Production прогоните это же обновление на Test и smoke-тесты.

### 10.3. Откат

- API: сохраняйте предыдущую папку `/opt/groupgame/prod/api.prev` и возвращайте её symlink/rsync.
- Web: предыдущий `/opt/groupgame/prod/web.prev`.
- БД: восстанавливайте из дампа **только вместе с откатом кода**, иначе возможна несовместимость
  схемы.

---

## 11. Частые проблемы

| Симптом | Причина / решение |
|---|---|
| `ssh: connect to host <IP> port 22: Connection timed out` | Внешний firewall Aeza/UFW; откройте 2222 в панели и `ufw allow 2222/tcp`; используйте консоль Aeza |
| `Connection refused` на 22/2222 | sshd не слушает: `systemctl status ssh`, `ss -lntp`; проверьте `Port` в `sshd_config.d` |
| SSH-ключ не работает, пароль тоже | Проверьте `authorized_keys` права (`700` каталог, `600` файл, владелец `groupgame`) и `PasswordAuthentication` |
| Nginx: `cannot load certificate` | Сертификат не выпущен/неверный домен; проверьте DNS и `certbot certificates` |
| API 500 после деплоя | Не применены миграции Production, не задан `Jwt__SigningKey`, неверный `ConnectionStrings__Default` |
| API не стартует: «Симулятор оплаты запрещён» | В prod env стоит `Simulated`; поставьте `Disabled`/реального провайдера |
| CORS-ошибка | `Cors__AllowedOrigins__0` не равен origin web-домена; проверьте `https` |
| Фото не открываются | nginx `/uploads/` проксирует не на тот API-порт; проверьте 5443/5444 и права `wwwroot/uploads` |
| Test показывает production-данные | В `/etc/groupgame/test-api.env` указана `GroupeGameBase`; исправьте на `GroupeGameBaseTest` и перезапустите Test |
| `efbundle` не запускается | Нет `chmod +x`, неверный RID (нужен `linux-x64`), не задан `ConnectionStrings__Default` |
| Certbot не выпускает сертификат | DNS ещё не указывает на IP, закрыт 80, неверный `/var/www/certbot` |

---

## 12. Чек-лист перед публикацией

- [ ] DNS: 4 A-записи указывают на VPS.
- [ ] SSH: вход по ключу на 2222 работает; root-логин выключен; пароль по возможности выключен.
- [ ] Firewall: открыты только 2222/80/443; 5432/5443/5444 наружу закрыты.
- [ ] Production: `ASPNETCORE_ENVIRONMENT=Production`, БД `GroupeGameBase`, `AutoMigrate=false`,
      `Payments__Provider=Disabled` (пока нет провайдера), уникальный `Jwt__SigningKey`.
- [ ] Test: `ASPNETCORE_ENVIRONMENT=Test`, БД `GroupeGameBaseTest`, `Database__AutoMigrate=true`,
      `Payments__Provider=Simulated`.
- [ ] Production миграции применены efbundle; выполнен однократный bootstrap с `AutoMigrate=true`, затем возвращён `false`; админ создан, пароль сменён.
- [ ] Test `/api/system/info` показывает `environment=Test`, `demoAccessEnabled=false` и пустой `demoAccounts`.
- [ ] Production `/api/system/info` показывает `environment=Production` и `demoAccessEnabled=false`.
- [ ] Web: обе SPA открываются по HTTPS, каталог/вход/фото/галерея работают.
- [ ] CORS настроен на web-домены.
- [ ] Бэкап БД и `wwwroot/uploads` сделан и проверен; снапшот Aeza включён.
- [ ] Test по возможности ограничен по IP/VPN или basic auth.

---

## 13. Полезные команды

```bash
# статусы
systemctl status groupgame-prod-api groupgame-test-api nginx postgresql --no-pager

# логи
journalctl -u groupgame-prod-api -n 100 --no-pager
journalctl -u groupgame-test-api -n 100 --no-pager
journalctl -u nginx -n 100 --no-pager

# порты
ss -lntp

# конфиги nginx
nginx -t

# сертификаты
certbot certificates

# ручной запуск API для отладки (порт 5443) — проще через systemd-окружение:
sudo systemctl stop groupgame-prod-api
sudo systemctl start groupgame-prod-api
# или посмотреть, какие env видит служба:
sudo systemctl show groupgame-prod-api -p EnvironmentFiles -p ExecStart
```
