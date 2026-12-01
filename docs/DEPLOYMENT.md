# Публикация Group Game в Production

Инструкция для ручного выпуска рабочей версии: backend, веб-приложение, мобильный клиент
(Android APK/AAB) и PostgreSQL. Все шаги выполняются **вручную**; автосборок/автодеплоя в
репозитории нет (APK — принципиально только вручную).

> Для развёртывания **Test и Production одновременно на одном VPS Ubuntu 26.04 (aeza.net)**,
> включая первый вход через консоль Aeza, когда SSH-порт 22 недоступен, используйте отдельную
> инструкцию: [`DEPLOYMENT_TEST_PROD_AEZA.md`](DEPLOYMENT_TEST_PROD_AEZA.md).
> Если SSH запрещён корпоративной политикой — [`DEPLOYMENT_NO_SSH_AEZA.md`](DEPLOYMENT_NO_SSH_AEZA.md)
> (консоль Aeza + HTTPS-доставка артефактов, без SSH).

Архитектура режимов — ТЗ v4.0 §5: **Production использует только `GroupeGameBase`**, демо-данные
не создаются, оплата — через **внешний реальный провайдер** (симулятор запрещён; пока провайдер
не выбран — временный `Payments:Provider=Disabled` и ручная активация администратором, `Simulated`
в Production ломает старт; ADR-0004).

---

## 0. Что входит в релиз

| Артефакт | Что это | Куда публикуется |
|---|---|---|
| `artifacts/production/api` | ASP.NET Core backend (Release), собран под **linux-x64 self-contained** | VPS с Ubuntu (systemd), .NET runtime не требуется |
| `artifacts/production/web` | собранная SPA (admin + player) | nginx / IIS / статический хостинг с HTTPS |
| `apps/mobile/dist/groupgame-mobile-<version>-...-release.aab` / `.apk` | Android-приложение | Google Play (AAB) или ручная установка (APK) |
| PostgreSQL `GroupeGameBase` | рабочая БД | сервер PostgreSQL |

Порядок выпуска: **БД → backend → web → mobile → проверка**.

---

## 1. Подготовка сервера

Минимально нужно:

- PostgreSQL 14+ (лучше 16), отдельная БД `GroupeGameBase`, отдельный пользователь БД с правами
  только на эту БД.
- .NET 10 Runtime (ASP.NET Core Runtime) — если публикация framework-dependent; либо ничего, если
  self-contained.
- HTTPS-сертификат публичного CA для домена API (`api.<домен>`) и домена веб-приложения
  (`app.<домен>`) — Kestrel и nginx/IIS.
- DNS-записи для API и веб-доменов.
- Исходящая сеть для push (Expo) и карт (OSM/Nominatim) — либо прокси.

> Порты: API — только 443/5443 по HTTPS (HTTP-листенеры не используются), веб — 443.
> Секреты на сервере храните в secret manager / переменных окружения службы, не в файлах репозитория.

---

### 1.1. Рекомендуемые параметры VPS (Ubuntu)

VPS — Linux **Ubuntu 24.04 LTS** (или 22.04 LTS), архитектура **x86_64**. На одном сервере
размещаются: nginx (TLS + статика web), backend API, PostgreSQL. Этого достаточно для старта
(первые сотни–тысячи пользователей, десятки игр/день).

| Конфигурация | vCPU | RAM | Диск | Swap | Когда брать |
|---|---|---|---|---|---|
| **Старт (рекомендуется)** | **2** | **4 ГБ** | **80 ГБ NVMe** | 2 ГБ | Production с вебом, API и БД на одном сервере; ~100–1000 активных пользователей |
| Минимальная (тест/пилот) | 1 | 2 ГБ | 40 ГБ SSD | 1–2 ГБ | Внутренний тест, мало трафика; возможны замедления при сборке/бэкапе |
| Рост | 4 | 8 ГБ | 100–160 ГБ NVMe | 2–4 ГБ | Больше игр/уведомлений, рост БД и файлов; или БД выносится на отдельный сервер |
| Раздельно (масштаб) | API 2/4 ГБ + PostgreSQL 2/4–8 ГБ | — | по данным | — | Когда БД и приложение мешают друг другу / нужен managed PostgreSQL |

Дополнительно:

- **IPv4 — 1 публичный** (IPv6 опционально), достаточная полоса (обычно 100 Мбит/с+).
- **SSH только по ключу**, порт 22; открыты наружу только **22, 80, 443**. API-порт 5443 наружу не
  публикуется — nginx проксирует на `127.0.0.1`.
- **Провайдер:** любой с Ubuntu 24.04 и снапшотами/бэкапами (Hetzner, Timeweb, Selectel, DigitalOcean,
  Yandex Cloud и т.п.). Обязательны снапшоты/резервные копии диска.
- **Диск:** NVMe предпочтителен (PostgreSQL + WAL + логи); 80 ГБ хватает с запасом на ОС, .NET,
  БД и загруженные файлы (`wwwroot/uploads` API) на старте.
- **Swap 2 ГБ** — страховка от OOM при пиковых нагрузках и сборке.
- **Сборка:** backend/web собираются локально/в CI **сразу под linux-x64 self-contained**
  (`scripts\publish-production.ps1`) и загружаются на VPS — .NET runtime на сервере не нужен,
  деплой = копирование папки. Если собирать на VPS — временно нужен .NET SDK и больше RAM/CPU;
  Android APK на VPS не собирается.
- **Бэкапы:** ежедневный `pg_dump` (сжатый) + копия `wwwroot/uploads` + снапшот диска; хранить
  вне VPS (S3/другой сервер), проверять восстановление.
- **Мониторинг:** внешний uptime-check `/health/ready`, алерты по диску/RAM/CPU, `journalctl`/логи.

#### Базовая настройка Ubuntu 24.04 (кратко)

```bash
# 1) пользователь и firewall
adduser groupgame && usermod -aG sudo groupgame
ufw allow OpenSSH && ufw allow 'Nginx Full' && ufw enable

# 2) swap 2 ГБ
fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile
echo '/swapfile none swap sw 0 0' >> /etc/fstab

# 3) .NET 10 runtime (framework-dependent публикация)
#    официальные пакеты Microsoft для Ubuntu 24.04
apt-get update && apt-get install -y wget gpg
wget -qO- https://packages.microsoft.com/keys/microsoft.asc | gpg --dearmor > /usr/share/keyrings/microsoft.gpg
echo "deb [arch=amd64 signed-by=/usr/share/keyrings/microsoft.gpg] https://packages.microsoft.com/ubuntu/24.04/prod noble main" \
  > /etc/apt/sources.list.d/microsoft.list
apt-get update && apt-get install -y aspnetcore-runtime-10.0

# 4) PostgreSQL 16 (из репозитория Ubuntu)
apt-get install -y postgresql postgresql-contrib
sudo -u postgres psql -c "CREATE USER groupgame_prod WITH PASSWORD '<сильный пароль>';"
sudo -u postgres psql -c 'CREATE DATABASE "GroupeGameBase" OWNER groupgame_prod;'

# 5) nginx + Let's Encrypt
apt-get install -y nginx certbot python3-certbot-nginx
# конфиги ниже; затем: certbot --nginx -d app.<домен> -d api.<домен>
```

**Схема TLS (рекомендуется):** публичный TLS на nginx (Let's Encrypt), Kestrel слушает HTTPS на
`127.0.0.1:5443` с внутренним сертификатом (или тем же PFX). nginx проксирует API:

```nginx
# api.<домен>
server {
    listen 443 ssl http2;
    server_name api.<домен>;
    ssl_certificate     /etc/letsencrypt/live/api.<домен>/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/api.<домен>/privkey.pem;

    location / {
        proxy_pass https://127.0.0.1:5443;
        proxy_ssl_verify off;            # внутренний Kestrel-сертификат
        proxy_set_header Host $host;
        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto https;
    }
}
```

Веб-домен `app.<домен>` — статика `artifacts/production/web` c SPA-fallback (см. раздел 4).
`Https:Enforce` при такой схеме можно оставить `true` (Kestrel видит HTTPS через прокси).

---

## 2. База данных

### 2.1. Создание БД и пользователя

```sql
CREATE USER groupgame_prod WITH PASSWORD '<сильный пароль>';
CREATE DATABASE "GroupeGameBase" OWNER groupgame_prod;
```

Строка подключения (передаётся только через окружение):

```
Host=<pg-host>;Port=5432;Database=GroupeGameBase;Username=groupgame_prod;Password=<пароль>;Application Name=GroupGame.Production
```

### 2.2. Миграции (в Production только вручную)

`appsettings.Production.json` содержит `Database:AutoMigrate=false`. Примените миграции одним из способов:

**Вариант A — из репозитория с env-строкой подключения:**

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:ConnectionStrings__Default = 'Host=...;Database=GroupeGameBase;Username=groupgame_prod;Password=...'
dotnet ef database update -p src/GroupGame.Infrastructure -s src/GroupGame.Api --configuration Release
```

**Вариант B — bundle миграций (рекомендуется для сервера без SDK):**

```powershell
dotnet ef migrations bundle -p src/GroupGame.Infrastructure -s src/GroupGame.Api `
    --configuration Release -r linux-x64 --self-contained -o artifacts/production/efbundle
# на сервере:
$env:ConnectionStrings__Default = '...'
.\efbundle.exe
```

Проверка «нет неприменённых изменений модели» (как в CI):

```powershell
dotnet ef migrations has-pending-model-changes -p src/GroupGame.Infrastructure -s src/GroupGame.Api --configuration Release
```

### 2.3. Первый администратор

В Production демо-данные не создаются. Скрипт инициализации при первом старте создаёт справочники
(роли, права, тарифы) и администратора, если заданы:

```
Seed__AdminEmail=admin@<домен>
Seed__AdminPassword=<надёжный пароль>
```

Пароль смените после первого входа. Второго администратора можно назначить в админ-панели
(«Пользователи → роли», только Administrator).

### 2.4. Бэкапы

- Включите `pg_dump`/WAL-архив и регулярную проверку восстановления.
- Перед каждым обновлением схемы — свежий бэкап.

---

## 3. Backend: сборка и запуск

### 3.1. Публикация

```powershell
# из корня репозитория, API не должен быть запущен (или добавьте -ForceStopApi)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish-production.ps1 `
    -ApiBaseUrl https://api.<домен> -ForceStopApi
```

По умолчанию backend собирается **сразу под Linux**: `linux-x64`, `self-contained` (ELF-бинарник
`GroupGame.Api` + `.so`, runtime на VPS не нужен). Скрипт:

- собирает backend в Release (`dotnet publish`) → `artifacts/production/api`;
- проверяет production-конфиг: `Payments:Provider` не `Simulated` (сейчас временно `Disabled` — внешний
  провайдер ещё не выбран, после подключения указывается `<провайдер>`), `AutoMigrate=false`,
  `Jwt:SigningKey` пуст (секрет только из окружения);
- собирает admin-web с `VITE_API_BASE_URL=https://api.<домен>` → `artifacts/production/web`.

Полезные варианты:

```powershell
# ускоренный холодный старт (ReadyToRun, cross-compile с Windows работает)
... -ReadyToRun

# framework-dependent (меньше размер, нужен aspnetcore-runtime-10.0 на VPS)
... -SelfContained $false

# ARM-сервер
... -Runtime linux-arm64
```

> **Native AOT не используется** (ADR-0003): в .NET 10 EF Core AOT остаётся экспериментальным
> (нужны compiled model/предкомпилированные запросы), а архитектура использует рефлексию и
> сканирование модулей; кросс-компиляция AOT Linux с Windows также не поддерживается. Вместо AOT —
> self-contained `linux-x64` + ReadyToRun + Server GC, без trimming.

### 3.2. Обязательные переменные окружения

| Переменная | Значение |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__Default` | PostgreSQL, `Database=GroupeGameBase` |
| `Jwt__SigningKey` | случайный секрет ≥ 32 символов (уникальный для окружения) |
| `Seed__AdminEmail`, `Seed__AdminPassword` | первичный администратор (однократно) |
| `Cors__AllowedOrigins__0` | `https://app.<домен>` (и другие разрешённые origin) |
| `Https__Port` | внешний HTTPS-порт (обычно 443) |
| `Kestrel__Certificates__Default__Path` / `...__Password` | публичный PFX, если TLS терминирует Kestrel |
| `Push__ExpoAccessToken` | токен Expo для push (пусто = in-app без push) |

`Payments__Provider` в Production не может быть `Simulated` (API не стартует). Production рассчитан
на внешний реальный провайдер; пока сервис не выбран, стоит временный `Disabled`: онлайн-оплата
недоступна (checkout `503`), подписку активирует администратор вручную. После выбора провайдера —
реализация `IPaymentGateway` + `Payments__Provider=<провайдер>` (API не меняется, ADR-0004).

### 3.3. Запуск в режиме Production

**Ubuntu (production, systemd) — основной вариант:**

```bash
# 1. пользователь и каталоги
sudo useradd --system --home /opt/groupgame --shell /usr/sbin/nologin groupgame || true
sudo install -d -o groupgame -g groupgame -m 750 /opt/groupgame/api /opt/groupgame/api/wwwroot \
  /opt/groupgame/api/.local /etc/groupgame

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

### 3.4. Проверка backend

```powershell
curl https://api.<домен>/health/ready      # 200
curl https://api.<домен>/openapi/v1.json   # контракт
```

---

## 4. Веб-приложение

Собирается скриптом `publish-production.ps1` (см. 3.1) в `artifacts/production/web`.
Самостоятельно:

```powershell
cd apps\admin-web
npm ci
$env:VITE_API_BASE_URL = 'https://api.<домен>'
npm run build          # dist/
Remove-Item Env:VITE_API_BASE_URL
```

Раздача — статика с HTTPS и SPA-fallback на `index.html`. Пример nginx:

```nginx
server {
    listen 443 ssl http2;
    server_name app.домен;

    ssl_certificate     /etc/ssl/groupgame/fullchain.pem;
    ssl_certificate_key /etc/ssl/groupgame/privkey.pem;
    add_header Strict-Transport-Security "max-age=31536000; includeSubDomains" always;

    root /opt/groupgame/web;
    index index.html;

    location /assets/ {
        add_header Cache-Control "public, max-age=31536000, immutable";
        try_files $uri =404;
    }

    # Загруженные файлы (фото площадок, аватары) раздаёт API.
    location /uploads/ {
        proxy_pass https://api.<домен>/uploads/;
        proxy_ssl_server_name on;
    }

    location / {
        try_files $uri $uri/ /index.html;
    }
}
```

CORS на backend должен включать `https://app.<домен>` (и другие домены клиентов). В production
Vite больше не проксирует `/api` — используется абсолютный `VITE_API_BASE_URL`.

---

## 5. Android: подпись и публикация

> Тестовый APK (`scripts\build-apk.ps1` без `-Production`) подписан debug-ключом и доверяет
> dev-сертификату — **для Google Play он не подходит**. Публикационная сборка — только
> `-Production` и только вручную.

### 5.1. Подготовка приложения

1. В `apps/mobile/app.json` задайте **постоянный** bundle id (менять после публикации нельзя):
   `expo.android.package` (например `com.<company>.groupgame`) и `expo.ios.bundleIdentifier`.
2. Поднимите версию: `expo.version` (versionName) и `expo.android.versionCode` (versionCode,
   каждую публикацию **увеличивать**).
3. Иконка/splash — `assets/icon.png`, `adaptive-icon.png`, `splash-icon.png` (логотип Group Games).
4. Проверьте `permissions` (INTERNET; остальные добавляются по мере надобности).
5. Для физических устройств API должен быть доступен по публичному HTTPS-домену — передайте его в
   сборку через `-ApiUrl https://api.<домен>` (адрес вшивается в JS-бандл).

### 5.2. Release-keystore (создаётся один раз)

```powershell
New-Item -ItemType Directory -Force -Path .local\release | Out-Null
keytool -genkeypair -v -storetype PKCS12 `
  -keystore .local\release\groupgame-release.keystore `
  -alias groupgame -keyalg RSA -keysize 2048 -validity 10000
```

- Keystore и пароли храните в защищённом месте (не в git; `.local/` уже git-ignored).
- При включённом **Play App Signing** этот ключ становится upload-ключом; ключ подписи Google хранит у себя.

### 5.3. Сборка AAB (для Google Play) или APK (для QA/ручной установки)

```powershell
# из корня репозитория
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-apk.ps1 `
    -Production `
    -ApiUrl https://api.<домен> `
    -KeystorePath .local\release\groupgame-release.keystore `
    -KeystorePassword '<store-pass>' `
    -KeyAlias groupgame `
    -KeyPassword '<key-pass>' `
    -VersionCode 2 `
    -Format aab `
    -Arch 'arm64-v8a,armeabi-v7a' `
    -Clean
```

- `-Format apk` — release APK (release-подпись, без dev-сертификата), `-Format both` — и APK, и AAB.
- Скрипт сам: prebuild, версии SDK/NDK, release signingConfig в `android/app/build.gradle`, сборка
  `bundleRelease`/`assembleRelease`, выкладка в `apps/mobile/dist/`.
- После сборки скрипт возвращает `node_modules` в обычный каталог (dev-серверы работают).
- Проверка подписи: `apksigner verify --print-certs <apk>`;
  AAB — `bundletool build-apks --bundle=... --output=...` и установка на тестовое устройство.

### 5.4. Публикация в Google Play

1. Google Play Console → создать приложение (`local...` замените на свой package).
2. Заполнить: store listing (иконка 512×512, скриншоты, описание), категория, контент-рейтинг,
   Data safety, политика конфиденциальности, доступ к приложению (тестовый аккаунт для ревью).
3. Загрузить AAB во **внутреннее тестирование** → прогнать smoke → закрытое → открытое/Production.
4. Требования на момент релиза: targetSdk 36, AAB, подпись, 64-bit (arm64-v8a) — сборка выше это
   обеспечивает.
5. Версия: каждый релиз — новый `versionCode` (2, 3, 4, …).

### 5.5. iOS (кратко)

Локальная Windows-сборка iOS невозможна. Используйте **EAS Build** (expo.dev): Apple Developer
аккаунт, `eas build --platform ios`, сертификаты/EAS credentials, затем TestFlight → App Store.
Bundle id должен совпадать с `expo.ios.bundleIdentifier`.

---

## 6. Чек-лист Production-конфигурации

- [ ] `ASPNETCORE_ENVIRONMENT=Production`
- [ ] БД — только `GroupeGameBase`; строка подключения из окружения
- [ ] `Payments:Provider=Disabled` временно (внешний провайдер ещё не выбран; `Simulated` → API не стартует). После подключения провайдера — `Payments:Provider=<провайдер>`
- [ ] `Database:AutoMigrate=false`, миграции применены вручную
- [ ] Демо-данных нет (создаются только справочники + админ из `Seed__*`)
- [ ] `Jwt__SigningKey` задан (≥32 символов, уникальный), не в репозитории
- [ ] Публичный HTTPS-сертификат (Kestrel или reverse-proxy), HTTP-листенеров нет
- [ ] CORS = ровно домены веб-клиентов (https)
- [ ] `Seed__AdminEmail`/`Seed__AdminPassword` заданы для первого старта, пароль сменён
- [ ] Push-токен Expo (если нужны push)
- [ ] Ежедневный бэкап PostgreSQL настроен и проверен (`groupgame-db-backup.timer` / cron, retention, копия вне сервера)
- [ ] Логи/health-мониторинг подключены, секретов/PII в логах нет
- [ ] Android: сменили package/versionCode, release-keystore, AAB подписан
- [ ] Мобильный клиент собран с `-ApiUrl https://api.<домен>` (не localhost)

---

## 7. Проверка после публикации (smoke)

1. `GET https://api.<домен>/health/ready` → 200.
2. Вход администратора (`Seed__AdminEmail`) в `https://app.<домен>`; на странице входа в Production
   блок «Демо-доступы» отсутствует.
3. Каталог игр открывается, игрок может записаться/отмениться.
4. Организатор с Premium создаёт игру и личный зал.
5. Уведомления приходят (in-app; push — если настроен).
6. **Оплата:** пока внешний реальный провайдер не подключён — checkout Premium → `503 PAYMENT_UNAVAILABLE`,
   администратор вручную активирует подписку (раздел «Подписки»). После подключения провайдера —
   оплата проходит через него; ручное подтверждение остаётся для офлайн/спорных платежей.
7. Мобильный клиент (APK/AAB-сборка) входит и работает против `https://api.<домен>`.
8. Проверка фоновых задач: за 12 часов до игры приходит `Reminder12h` (на тестовой игре).

---

## 8. Обновления и откат

1. Бэкап БД (`pg_dump`).
2. Применить новые миграции (см. 2.2).
3. Развернуть новый backend (`artifacts/production/api`) и web (`artifacts/production/web`).
4. Перезапустить службу, проверить `/health/ready`.
5. Прогнать smoke из раздела 7.
6. Android: увеличить `versionCode`, собрать новый AAB, загрузить в Play.

**Откат:** вернуть предыдущий каталог `api`/`web`, перезапустить службу; БД — восстановить из бэкапа,
если миграции несовместимы. Миграции EF Core обратны (`dotnet ef database update <предыдущая>`), но
на проде безопаснее восстановление бэкапа.

---
## 9. Бэкапы и синхронизация баз данных

### 9.1. Linux (Ubuntu) — основной вариант для сервера

Скрипты (bash, без PowerShell):

| Скрипт | Назначение |
|---|---|
| `scripts/db-backup.sh` | ежедневный `pg_dump -Fc` + проверка `pg_restore -l` + ротация + лог |
| `scripts/db-sync.sh` | копия `GroupeGameBase` → `GroupeGameBaseTest` (DROP/CREATE + restore + сверка) |

Готовые systemd-юниты: `deploy/systemd/groupgame-db-backup.{service,timer}` и (опционально)
`deploy/systemd/groupgame-db-sync.{service,timer}`; пример env-файла —
`deploy/groupgame-db.env.example`. Скопируйте на сервер `scripts/db-backup.sh`, `scripts/db-sync.sh`
и каталог `deploy/` (или клонируйте репозиторий в `/opt/groupgame`). Нужен пакет
`postgresql-client` (обычно уже установлен вместе с сервером PostgreSQL).

**Установка на сервере** (пусть репозиторий/артефакты лежат в `/opt/groupgame`):

```bash
# 1. каталоги и права
sudo install -d -o groupgame -g groupgame -m 750 /var/backups/groupgame /etc/groupgame

# 2. пароль и параметры (файл не в git!)
sudo install -o root -g groupgame -m 640 \
  /opt/groupgame/deploy/groupgame-db.env.example /etc/groupgame/db-maintenance.env
sudo nano /etc/groupgame/db-maintenance.env        # PGPASSWORD=..., GROUPGAME_PG_USER=groupgame_prod

# 3. systemd-таймер ежедневного бэкапа (03:00)
sudo cp /opt/groupgame/deploy/systemd/groupgame-db-backup.service \
        /opt/groupgame/deploy/systemd/groupgame-db-backup.timer /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now groupgame-db-backup.timer
systemctl list-timers | grep groupgame

# 4. проверить и запустить вручную
sudo systemctl start groupgame-db-backup.service
journalctl -u groupgame-db-backup.service -n 50 --no-pager
ls -lh /var/backups/groupgame/
```

Ручной запуск без systemd:

```bash
sudo -u groupgame /opt/groupgame/scripts/db-backup.sh \
  --db GroupeGameBase --out /var/backups/groupgame --retention 14
```

Параметры скрипта: `--db NAME[,NAME]`, `--out DIR`, `--retention DAYS`, `--host`, `--port`,
`--user`, `--pg-bin DIR`; переменные окружения: `GROUPGAME_PG_HOST`, `GROUPGAME_PG_PORT`,
`GROUPGAME_PG_USER`, `GROUPGAME_DB`, `GROUPGAME_BACKUP_DIR`, `GROUPGAME_BACKUP_RETENTION_DAYS`.
Пароль — только `PGPASSWORD`/`~/.pgpass` (или env-файл systemd), в репозиторий не попадает.

**Вариант с cron (если systemd не используется):**

```cron
# /etc/cron.d/groupgame-backup
0 3 * * * groupgame . /etc/groupgame/db-maintenance.env; /opt/groupgame/scripts/db-backup.sh >> /var/log/groupgame-backup.log 2>&1
```

Дампы имеют права `600`, храните их **вне сервера** (S3/другой хост через `rsync`/`scp`) и
периодически проверяйте восстановление. Retention по умолчанию 14 дней.

### 9.2. Windows (локальная разработка)

На Windows-машине те же задачи выполняют PowerShell-скрипты:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-backup.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-backup.ps1 -InstallTask   # 03:00
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-sync.ps1
```

Бэкапы — в `.local\backups` (git-ignored), лог `backup.log`; задача Task Scheduler работает в
режиме «Interactive only», для сервера используйте Linux-вариант из 9.1.

### 9.3. Копия Production → Test (`GroupeGameBase` → `GroupeGameBaseTest`)

```bash
# вручную (целевая БД пересоздаётся!)
sudo -u groupgame /opt/groupgame/scripts/db-sync.sh \
  --source GroupeGameBase --target GroupeGameBaseTest

# сохранить промежуточный дамп
... --keep-dump
```

Скрипт делает дамп источника, завершает соединения, делает `DROP/CREATE` тестовой БД,
восстанавливает данные и сверяет `Users`/`__EFMigrationsHistory`. Учётной записи
`GROUPGAME_PG_USER` нужны права `CREATEDB` (обычно используется `postgres` или отдельная
роль с `CREATEDB`); бэкапу достаточно прав на чтение БД. **Защита:** цель обязана
содержать `Test` — перезаписать Production-БД этим скриптом нельзя.

Ежедневно по расписанию (опционально, только для dev/test-контура):

```bash
sudo cp /opt/groupgame/deploy/systemd/groupgame-db-sync.service \
        /opt/groupgame/deploy/systemd/groupgame-db-sync.timer /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now groupgame-db-sync.timer      # 04:00
```

Не включайте sync-таймер на production-сервере, если рядом нет тестового контура.

### 9.4. Восстановление из бэкапа

```bash
# пересоздать БД (внимание: данные текущей БД теряются) и восстановить
sudo -u postgres psql -c 'DROP DATABASE IF EXISTS "GroupeGameBase" WITH (FORCE)'
sudo -u postgres psql -c 'CREATE DATABASE "GroupeGameBase" OWNER groupgame_prod'
sudo -u groupgame pg_restore -h 127.0.0.1 -U groupgame_prod -d GroupeGameBase \
  --no-owner --no-privileges /var/backups/groupgame/GroupeGameBase-<timestamp>.dump
```

После восстановления проверьте `/health/ready`, вход администратора и каталог игр.

## 10. Частые проблемы

| Симптом | Причина/решение |
|---|---|
| API не стартует с «Симулятор оплаты … запрещён в Production» | В Production задан `Payments__Provider=Simulated`; задайте внешнего провайдера (когда выбран) или временный `Disabled` |
| checkout 503 `PAYMENT_UNAVAILABLE` | Внешний провайдер ещё не подключён (`Disabled`) — активируйте подписку вручную; после выбора провайдера настройте `Payments__Provider` |
| 500 после деплоя | Не задан `Jwt__SigningKey` (или короче 32 символов) / не применены миграции |
| CORS-ошибки в браузере | `Cors__AllowedOrigins__*` не совпадают с https-доменом приложения |
| «Failed to find target android-37.0» при APK | Не установлены SDK/NDK — используйте `scripts\build-apk.ps1` (сам проверит/доставит JDK, SDK, ninja) |
| APK не устанавливается поверх старого | Разная подпись (debug vs release) — удалите старое приложение или используйте один keystore |
| Play отклоняет AAB | Не сменён package/versionCode, targetSdk < 36, нет политики конфиденциальности/Data safety |

Дополнительно: `README.md` (запуск и режимы), `docs/ARCHITECTURE.md` (безопасность/эксплуатация),
`scripts/publish-production.ps1`, `scripts/build-apk.ps1 -Production`.
