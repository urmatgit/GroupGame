# Публикация Group Game в Production

Инструкция для ручного выпуска рабочей версии: backend, веб-приложение, мобильный клиент
(Android APK/AAB) и PostgreSQL. Все шаги выполняются **вручную**; автосборок/автодеплоя в
репозитории нет (APK — принципиально только вручную).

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
dotnet ef database update -p src/GroupGame.Infrastructure -s src/GroupGame.Api -c Release
```

**Вариант B — bundle миграций (рекомендуется для сервера без SDK):**

```powershell
dotnet ef migrations bundle -p src/GroupGame.Infrastructure -s src/GroupGame.Api `
    -c Release -r linux-x64 --self-contained -o artifacts/production/efbundle
# на сервере:
$env:ConnectionStrings__Default = '...'
.\efbundle.exe
```

Проверка «нет неприменённых изменений модели» (как в CI):

```powershell
dotnet ef migrations has-pending-model-changes -p src/GroupGame.Infrastructure -s src/GroupGame.Api -c Release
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

### 3.3. Запуск

**Windows (служба).** Разместите `artifacts/production/api` на сервере, создайте службу:

```powershell
New-Service -Name GroupGameApi `
  -BinaryPathName '"C:\GroupGame\api\GroupGame.Api.exe" --urls https://0.0.0.0:443' `
  -StartupType Automatic
```

Переменные окружения службы задайте через `setx /M ASPNETCORE_ENVIRONMENT Production` (или
`appsettings`-файл вне репозитория + ACL), сертификат — через Kestrel-переменные выше.

**Linux (systemd):**

```ini
[Unit]
Description=Group Game API
After=network.target

[Service]
WorkingDirectory=/opt/groupgame/api
# self-contained публикация (по умолчанию):
ExecStart=/opt/groupgame/api/GroupGame.Api --urls https://127.0.0.1:5443
# framework-dependent (-SelfContained $false):
# ExecStart=/usr/bin/dotnet /opt/groupgame/api/GroupGame.Api.dll --urls https://127.0.0.1:5443
Environment=ASPNETCORE_ENVIRONMENT=Production
EnvironmentFile=/etc/groupgame/api.env
Restart=always
User=groupgame

[Install]
WantedBy=multi-user.target
```

Файл `/etc/groupgame/api.env` (права `600`, владелец `groupgame`) содержит переменные из таблицы.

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
- [ ] Ежедневный бэкап PostgreSQL настроен и проверен (`scripts\db-backup.ps1 -InstallTask` / cron, retention, копия вне сервера)
- [ ] Логи/health-мониторинг подключены, секретов/PII в логах нет
- [ ] Android: сменили package/versionCode, release-keystore, AAB подписан
- [ ] Мобильный клиент собран с `-ApiUrl https://api.<домен>` (не localhost)

---

## 7. Проверка после публикации (smoke)

1. `GET https://api.<домен>/health/ready` → 200.
2. Вход администратора (`Seed__AdminEmail`) в `https://app.<домен>`.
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

### 9.1. Ежедневный бэкап

Скрипт `scripts\db-backup.ps1` делает `pg_dump -Fc` (custom-format) базы в `.local\backups`,
проверяет целостность через `pg_restore -l`, ведёт `backup.log` и удаляет дампы старше
`-RetentionDays` (по умолчанию 14 дней).

```powershell
# разовый бэкап Production-БД
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-backup.ps1

# бэкап нескольких БД (например, prod + test)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-backup.ps1 `
    -Database GroupeGameBase,GroupeGameBaseTest

# ежедневная задача Windows Task Scheduler (03:00)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-backup.ps1 -InstallTask

# удалить задачу
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-backup.ps1 -UninstallTask
```

Параметры: `-Database`, `-OutputDir` (по умолчанию `.local\backups`), `-RetentionDays`,
`-PgBin` (если PostgreSQL не в стандартном пути), `-Time` (время задачи, по умолчанию `03:00`).

> На Windows задача создаётся в режиме «Interactive only» (выполняется, когда пользователь
> залогинен). Для сервера настройте «Run whether user is logged on or not» / запуск от сервисной
> учётной записи или используйте `cron` на Linux.

**Ubuntu (cron) для Production-БД:**

```bash
# /etc/cron.d/groupgame-backup
0 3 * * * postgres PGPASSWORD='<пароль>' pg_dump -h 127.0.0.1 -U groupgame_prod   -Fc --no-owner --no-privileges -f /var/backups/groupgame/GroupeGameBase-$(date +\%F-\%H\%M).dump GroupeGameBase
15 3 * * * postgres find /var/backups/groupgame -name 'GroupeGameBase-*.dump' -mtime +14 -delete
```

Копии храните **вне сервера** (S3/другой хост, `rsync`/`scp`) и регулярно проверяйте восстановление.

**Восстановление:**

```powershell
pg_restore -h 127.0.0.1 -U postgres -d GroupeGameBase --clean --if-exists `
    --no-owner --no-privileges .local\backups\GroupeGameBase-<timestamp>.dump
```

### 9.2. Копия Production → Test (`GroupeGameBase` → `GroupeGameBaseTest`)

Скрипт `scripts\db-sync.ps1` делает дамп `GroupeGameBase`, пересоздаёт `GroupeGameBaseTest`
(DROP/CREATE), восстанавливает данные и сверяет количество пользователей/миграций.

```powershell
# ручная синхронизация (целевая БД перезаписывается!)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db-sync.ps1

# сохранить промежуточный дамп
... -KeepDump

# ежедневная задача (04:00) — только для dev/test-контура
... -InstallTask
```

Правила безопасности: цель **обязана** содержать `Test` (Production-базу перезаписать нельзя),
источник и цель не могут совпадать. После синхронизации, если с `GroupeGameBaseTest` работал
Development-API, перезапустите его: `scripts\run-api.ps1 -Mode Development`.

**Ubuntu (аналог, dev-контур):**

```bash
pg_dump -h 127.0.0.1 -U groupgame_prod -Fc --no-owner --no-privileges GroupeGameBase > /tmp/prod.dump
psql -h 127.0.0.1 -U postgres -d postgres -c 'DROP DATABASE IF EXISTS "GroupeGameBaseTest"'
psql -h 127.0.0.1 -U postgres -d postgres -c 'CREATE DATABASE "GroupeGameBaseTest"'
pg_restore -h 127.0.0.1 -U postgres -d GroupeGameBaseTest --no-owner --no-privileges /tmp/prod.dump
```

---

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
