# Group Game

Платформа для поиска, создания и организации групповых спортивных игр (первый спорт — волейбол).
Реализация технического задания [`Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v4.md`](Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v4.md) (ТЗ v4.0; v3.0 — архив):
backend на ASP.NET Core (.NET 10) + PostgreSQL, веб-панель администратора на React + TypeScript,
мобильное приложение React Native + Expo, автотесты на xUnit.

| Компонент | Технологии | Папка |
|---|---|---|
| Backend REST API | ASP.NET Core 10, EF Core, PostgreSQL 16, Quartz.NET, JWT | [`src/`](src) |
| Панель администратора | React 19, TypeScript, Vite, React Query, Recharts | [`apps/admin-web/`](apps/admin-web) |
| Мобильное приложение | React Native, Expo, TypeScript, React Query | [`apps/mobile/`](apps/mobile) |
| Тесты | xUnit (unit + integration с реальной PostgreSQL) | [`tests/`](tests) |

## Содержание

- [Быстрый старт](#быстрый-старт)
- [Демо-доступы](#демо-доступы)
- [Что реализовано](#что-реализовано)
- [Архитектура и документация](#архитектура-и-документация)
- [Тесты и качество](#тесты-и-качество)
- [Структура репозитория](#структура-репозитория)
- [Ограничения и следующий этап](#ограничения-и-следующий-этап)

## HTTPS-only

Платформа работает **только по HTTPS**: HTTP-листенеры не запускаются, а если запрос всё же приходит
по http (например, из-за reverse-proxy), сервер перенаправляет его на HTTPS и отдаёт HSTS.

| Сервис | Адрес | Транспорт |
|---|---|---|
| Backend API | `https://127.0.0.1:5443` | HTTPS-only (Kestrel), сертификат `CN=localhost` из `CurrentUser\My` |
| Веб-приложение (Vite dev) | `https://127.0.0.1:5173` | HTTPS, `/api` проксируется на HTTPS-API |
| Мобильный клиент (Expo web) | `https://127.0.0.1:8082` | HTTPS-прокси → внутренний Metro `http://127.0.0.1:8081` |
| Мобильный клиент (Expo Go) | `EXPO_PUBLIC_API_URL=https://<lan-ip>:5443` | HTTPS; сертификат нужно доверить на устройстве |

Сертификат для локальной разработки создаётся автоматически:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\certs.ps1   # создать и доверить
```

Скрипт кладёт PFX в `.local\certs` (git-ignored), регистрирует его в Windows Cert Store и пытается
добавить в доверенные (`dotnet dev-certs https --trust`). Если браузер предупреждает — импортируйте
PFX из `.local\certs` в «Доверенные корневые центры сертификации».

В production используйте сертификаты публичного CA (Kestrel `Certificates:Default:Path/Password`
или reverse-proxy с TLS); HSTS включается автоматически, порт задаётся `Https:Port` (по умолчанию 5443).
## Быстрый старт

### 0. Требования

- .NET SDK 10 (закреплён `global.json`, версия 10.0.401)
- Node.js 20+ (проверено на 24), npm
- PostgreSQL 14+ (в репозитории есть `docker-compose.yml`; для этой машины — локальный кластер)
- Windows PowerShell 5.1 или PowerShell 7 (команды ниже — для Windows; на Linux/macOS замените
  `powershell -File scripts\x.ps1` на `pwsh scripts/x.ps1`)

### 1. База данных

Рабочее окружение этой машины — локальная служба PostgreSQL 14 на `localhost:5432`.
Базы данных зависят от режима запуска API (см. [Режимы запуска](#режимы-запуска-development--test--production)):

| Режим | База данных | Симулятор оплаты | Демо-данные |
|---|---|---|---|
| Development | `GroupeGameBaseTest` | да (демо-оплата) | да |
| Test | `GroupeGameBaseTest` | да (демо-оплата) | да |
| Production | `GroupeGameBase` | **внешний реальный** (провайдер не выбран → `Disabled`, активация админом) | нет (только справочники + админ из `Seed:*`) |

Отдельная база `GroupeGame_test` используется **только** интеграционными тестами xUnit
(`tests/GroupGame.IntegrationTests/Harness/TestDatabase.cs`), чтобы прогоны не затрагивали данные
dev/test-режима.

**Вариант A — уже установленный PostgreSQL (текущая конфигурация):**

```powershell
# базы создаются автоматически при первом старте API / первом прогоне тестов;
# вручную можно так:
#   CREATE DATABASE "GroupeGameBase"; CREATE DATABASE "GroupeGame_test";
# строка подключения: Host=127.0.0.1;Port=5432;Database=GroupeGameBase;Username=postgres;Password=...
```

**Вариант B — Docker (для другой машины/CI):**

```powershell
copy .env.example .env      # укажите POSTGRES_* и ConnectionStrings__Default
docker compose up -d
```

**Вариант C — свой кластер без службы PostgreSQL:**

```powershell
# инициализирует кластер в .local/pgdata на порту 55432 и создаёт groupgame_dev/groupgame_test
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db.ps1
```

Строка подключения читается из `ConnectionStrings__Default` (переменная окружения имеет приоритет
над `appsettings*.json`); шаблон — `.env.example`.

> Локальные dev-параметры БД лежат в `appsettings.Development.json` / `appsettings.Test.json`
> (только для этой машины). Для production строка подключения, `Jwt__SigningKey` и
> `Seed__AdminEmail`/`Seed__AdminPassword` задаются переменными окружения — в репозиторий они не попадают.

#### Бэкапы и копия БД

**Linux/Ubuntu (сервер):**

```bash
# ежедневный бэкап (pg_dump -Fc + проверка + ротация) → /var/backups/groupgame
sudo -u groupgame /opt/groupgame/scripts/db-backup.sh

# установить/включить ежедневный таймер (03:00)
sudo cp deploy/systemd/groupgame-db-backup.* /etc/systemd/system/
sudo systemctl daemon-reload && sudo systemctl enable --now groupgame-db-backup.timer
systemctl list-timers | grep groupgame

# копия Production-БД в тестовую: GroupeGameBase → GroupeGameBaseTest (цель перезаписывается)
sudo -u groupgame /opt/groupgame/scripts/db-sync.sh
```

**Windows (локальная разработка):** `scripts\db-backup.ps1`, `scripts\db-backup.ps1 -InstallTask`,
`scripts\db-sync.ps1` (бэкапы в `.local\backups`). Подробно, включая env-файл, cron и
восстановление — [`docs/DEPLOYMENT.md`](docs/DEPLOYMENT.md) §9.

### 1.1 Режимы запуска (Development / Test / Production)

Три режима задаются переменной `ASPNETCORE_ENVIRONMENT` (скрипт `run-api.ps1 -Mode`):

| Режим | `ASPNETCORE_ENVIRONMENT` | База | Симулятор оплаты | Демо-данные | Миграции |
|---|---|---|---|---|---|
| Разработка | `Development` | `GroupeGameBaseTest` | да | да | авто при старте |
| Тестовый | `Test` | `GroupeGameBaseTest` | да | да | авто при старте |
| Рабочий | `Production` | `GroupeGameBase` | **внешний реальный** (симулятор запрещён; пока провайдер не выбран — `Disabled`, ручная активация) | нет | только вручную (`-Migrate`) |

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Development  # разработка
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Test         # тестовый стенд
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Production   # рабочий режим
```

Правила режимов:

- **Production рассчитан на внешний реальный платёжный сервис** (ЮKassa/Stripe/Google Play/Apple —
  конкретный провайдер пока не выбран). Симулятор в Production запрещён: `Payments:Provider=Simulated`
  → API **не стартует** (fail fast). Пока провайдер не выбран/не подключён, в
  `appsettings.Production.json` стоит временная заглушка `Payments:Provider=Disabled`: checkout
  возвращает `503 PAYMENT_UNAVAILABLE`, а подписку активирует администратор вручную.
  Подключение провайдера — реализация `IPaymentGateway` + `Payments:Provider=<провайдер>`, без
  изменения API (ADR-0004).
- **Production использует только `GroupeGameBase`**, Development/Test — только `GroupeGameBaseTest`.
- В Production демо-пользователи/игры не создаются: сидируются только роли, права, тарифы и
  администратор из `Seed__AdminEmail` / `Seed__AdminPassword` (если заданы). Страница входа в
  Production **не показывает демо-доступы** (`GET /api/system/info` отдаёт их только вне Production).
- Production-секреты (`ConnectionStrings__Default`, `Jwt__SigningKey`, `Seed__*`) — только через
  переменные окружения. `run-api.ps1 -Mode Production` для локальной проверки использует
  fallback на локальные креды и печатает предупреждение.
- Интеграционные тесты xUnit работают с отдельной базой `GroupeGame_test` и режим запуска не меняют.

### 2. Backend

```powershell
# сборка
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1

# миграции (обычно применяются автоматически при старте в Development)
dotnet ef database update -p src/GroupGame.Infrastructure -s src/GroupGame.Api

# запуск API в нужном режиме
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\certs.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1 -Mode Development
# powershell ... scripts\run-api.ps1 -Mode Test
# powershell ... scripts\run-api.ps1 -Mode Production -Migrate
```

API: <https://127.0.0.1:5443>, интерактивная документация — <https://127.0.0.1:5443/scalar>,
OpenAPI — <https://127.0.0.1:5443/openapi/v1.json>, health — `/health` и `/health/ready`.
Скрипт сам создаёт нужную базу при первом запуске, печатает режим/базу/состояние оплаты.
В Development и Test база автоматически мигрируется и наполняется демо-данными; в Production
демо-данные не создаются, миграции — только с `-Migrate` (или `dotnet ef database update`).

### 3. Веб-панель администратора

```powershell
cd apps\admin-web
npm install
npm run dev              # https://localhost:5173 (HTTPS, сертификат из .local\certs)
npm run build      # production-сборка
npm test           # vitest
```

В dev-режиме Vite проксирует `/api` на HTTPS-backend (см. `vite.config.ts`); в production `VITE_API_BASE_URL` должен быть абсолютным **https**-адресом.

### 4. Мобильное приложение (Expo)

```powershell
cd apps\mobile
npm install
npx expo start          # QR-код для Expo Go / эмулятора
npx expo start --web --port 8081        # Metro (только 127.0.0.1, без TLS)
node scripts\https-proxy.mjs             # HTTPS-прокси: https://localhost:8082 (из корня репозитория)
npm test                # jest
npx tsc --noEmit        # проверка типов
```

Адрес API — `EXPO_PUBLIC_API_URL` (по умолчанию `https://127.0.0.1:5443`;
для эмулятора Android используйте `https://10.0.2.2:5443`; для физического устройства — LAN-адрес с доверенным сертификатом или reverse-proxy).
### 5. Публикация в Production

Пошаговая инструкция — [`docs/DEPLOYMENT.md`](docs/DEPLOYMENT.md). Для двух контуров Test + Production на одном VPS Ubuntu 26.04 (Aeza, в том числе первый вход без SSH на 22 порт) — [`docs/DEPLOYMENT_TEST_PROD_AEZA.md`](docs/DEPLOYMENT_TEST_PROD_AEZA.md). Кратко:

```powershell
# backend сразу под Linux (linux-x64 self-contained) + web (Production-режим)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish-production.ps1 `
    -ApiBaseUrl https://api.<домен> -ForceStopApi
# опционально: -ReadyToRun (быстрее старт), -SelfContained $false (нужен .NET runtime на VPS)

#### Запуск Production на Ubuntu

```bash
sudo install -d -o groupgame -g groupgame -m 750 /opt/groupgame/api /opt/groupgame/api/.local /etc/groupgame
sudo rsync -a --delete artifacts/production/api/ /opt/groupgame/api/
sudo install -o root -g groupgame -m 640 deploy/groupgame-api.env.example /etc/groupgame/api.env
sudo nano /etc/groupgame/api.env                 # ConnectionStrings__Default, Jwt__SigningKey, Seed__*
sudo cp deploy/systemd/groupgame-api.service /etc/systemd/system/
sudo systemctl daemon-reload && sudo systemctl enable --now groupgame-api
systemctl status groupgame-api --no-pager
curl -k https://127.0.0.1:5443/health/ready      # 200
```

Локально на Windows Production можно проверить так:
`scripts\run-api.ps1 -Mode Production -Migrate` (первый запуск) или
`scripts\run-api.ps1 -Mode Production` (миграции выключены, как в проде).

# Android AAB для Google Play — только вручную, с release-keystore
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-apk.ps1 `
    -Production -ApiUrl https://api.<домен> `
    -KeystorePath .local\release\groupgame-release.keystore `
    -KeystorePassword <pass> -KeyAlias groupgame -KeyPassword <pass> `
    -VersionCode 2 -Format aab -Clean
```

В Production действуют: `ASPNETCORE_ENVIRONMENT=Production`, база только `GroupeGameBase`,
демо-данные не создаются, симулятор запрещён (Production — под внешний реальный провайдер;
пока он не выбран — `Disabled` и ручная активация администратором), секреты — только через
переменные окружения. Подробный чек-лист, миграции, HTTPS/reverse-proxy,
публикация в Google Play/TestFlight и откат — в `docs/DEPLOYMENT.md`.

#### Сборка APK для установки на телефон

```powershell
# из корня репозитория (JDK 17, Android SDK и ninja скрипт доставит сам)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-apk.ps1
# готовый файл: apps\mobile\dist\groupgame-mobile-<version>-arm64-v8a.apk

# установка (USB-отладка включена):
adb install -r apps\mobile\dist\groupgame-mobile-0.1.0-arm64-v8a.apk
adb reverse tcp:5443 tcp:5443   # телефон 127.0.0.1:5443 -> API на ПК
```

- `-ApiUrl https://<LAN-IP>:5443` — собрать APK под другой адрес API (по умолчанию `https://127.0.0.1:5443`,
  что работает через `adb reverse`; для Wi-Fi нужен сертификат с SAN этого IP и backend на LAN-интерфейсе).
- `-Clean` — заново сгенерировать нативный проект (`expo prebuild`); `-Arch` — архитектура (по умолчанию `arm64-v8a`,
  для старых телефонов `armeabi-v7a` или `arm64-v8a,armeabi-v7a`).
- APK **release** с встроенным JS-бандлом, подписан debug-ключом: ставится на телефон вручную, но не для Google Play.
- Скрипт патчит сгенерированный `android/`: фиксирует compileSdk 37 / build-tools 37 / NDK 27.1, включает
  in-process Kotlin, доверяет dev-сертификату (для локального HTTPS API) и обходит Windows-ограничение
  MAX_PATH (короткий путь `node_modules` через junction + свежий ninja ≥ 1.12 + короткий `GRADLE_USER_HOME`).
- Требования: Android SDK с `platforms;android-37`, `build-tools;36.0.0` (или 37.0.0), `ndk;27.1.12297006`,
  CMake (проверяются скриптом), Node.js 20+ и `npm install` в `apps\mobile`.

### 5. Тесты

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1            # все
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1 -Unit      # только unit
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1 -Integration
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\smoke.ps1           # сквозной smoke по живому API
```

Интеграционные тесты работают с **реальной PostgreSQL** (`groupgame_test`), SQLite не используется
нигде (проверяется тестом `ArchitectureTests`).

## Демо-доступы

| Роль | E-mail | Пароль |
|---|---|---|
| Администратор | `admin@groupgame.local` | `Admin123!` |
| Модератор | `moderator@groupgame.local` | `Moderator123!` |
| Организатор (Premium) | `player1@groupgame.local` | `Player123!` |
| Игроки | `player2@groupgame.local` … `player6@groupgame.local` | `Player123!` |

Демо-данные: 3 вида спорта с уровнями, 2 города, 4 площадки, тарифы Free/Premium,
6 игр (Open / Full с резервом / Completed с оценками / Cancelled), уведомления,
2 жалобы (New и Resolved), запись личного blacklist и записи AuditLog для админ-панели.

## Что реализовано

**Архитектура backend — CQRS.** Application-слой переведён на Command/Query-разделение
(см. `docs/adr/0002-cqrs.md`): каждая мутация — команда с обработчиком `ICommandHandler`,
каждое чтение — запрос с обработчиком `IQueryHandler`; endpoint'ы только отправляют команду/запрос
через `ICommandDispatcher`/`IQueryDispatcher`, обработчики регистрируются автоматически
(`CqrsModule`). Никаких «сервисов»-смесей чтения и записи.

**Безопасность и качество.** По итогам аудита устранены ключевые находки: JWT-ключ больше не
подставляется по умолчанию вне Development (fail-fast), убран приём `access_token` из query-string,
все REST-группы лимитируются политикой `api` (300/мин на IP), добавлены защитные заголовки
(`X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`), расширение загрузки
фото теперь берётся из проверенного Content-Type (защита от stored-XSS), корневой маршрут больше
не ведёт на `/scalar` в Production, добавлен `appsettings.Production.json` (`AutoMigrate=false`,
обязательный `Jwt:SigningKey`, `AllowInvalid=false`). Остальные находки зафиксированы как known
limitations ниже.

**Аутентификация и профиль.** Регистрация, вход, refresh с ротацией, выход из сессии и со всех
устройств, восстановление пароля, подтверждение e-mail, список активных сессий, профиль с видами
спорта и уровнями, публичный профиль, показатели посещаемости, удаление аккаунта (анонимизация).
JWT access 15 минут + refresh 30 дней (в БД только хеш), пароли — PBKDF2 через ASP.NET Core Identity.

**Справочники.** Виды спорта, уровни (привязаны к спорту), города, площадки — управляются из
админ-панели без изменения кода.
**Карта площадок.** Любую площадку можно показать на карте, а при создании/редактировании —
указать точку кликом по карте (координаты подставляются в форму). Карта работает на тайлах
OpenStreetMap, которые проксирует backend (`/api/map/tiles/{z}/{x}/{y}`): браузеру/устройству не
нужен прямой доступ в интернет, ответы кэшируются в памяти и на диске, при недоступности тайлов
остаётся координатная сетка с меткой. Тайловый endpoint анонимный (картинки грузятся тегом `<img>`),
но ограничен rate-limiter-политикой и кэшем. Если у игры/площадки есть только адрес, точка находится
серверным геокодированием (`/api/map/geocode`, Nominatim), и карта открывается сразу по адресу.

**Игры.** Создание/редактирование/отмена, жизненный цикл `Draft → Open ⇄ Full → InProgress →
Completed / Cancelled`, история изменений, уведомления участникам при существенных изменениях.
Каталог **«Каталог»** с фильтрами (город, категория, формат — игра/тренировка/отдых/встреча, уровень, даты, время, цена/бесплатно, свободные места, площадка, статус, гео-радиус) и сортировкой в PostgreSQL; сервер сам считает занятость и статус набора. Платформа поддерживает не только спорт: пикники, встречи и другие активности. Описание события — Markdown с предпросмотром, организатор может прикрепить фото площадки; в участниках — фото, уровень и надёжность.
Две вкладки каталога: **«Список»** (по умолчанию) и **«На карте»** — найденные игры на карте по
координатам площадок, клик по маркеру открывает карточку игры.

**Участие и резерв.** Транзакционная запись с `pg_advisory_xact_lock` по игре и уникальным индексом
`(GameId, UserId)`: первые `MaxPlayers` — основной список, далее FIFO-резерв. При отмене участника
первый из резерва переводится в основной список **ровно один раз** даже при конкурентных запросах.
Дедлайн отмены (по умолчанию 3 часа), принудительная отмена организатором, исключение участника,
ручное продвижение, полная история статусов.

**Повторяющиеся игры.** Шаблоны (ежедневно / еженедельно / выбранные дни), DST-safe генерация
экземпляров в часовом поясе игры, идемпотентность через уникальный индекс, пауза влияет только на
будущие экземпляры.

**Посещаемость и рейтинги.** Отметки `Attended/NoShow/Excused` после завершения игры, сводка в
профиле; оценки 1–5 и отзывы только от подтверждённых участников, запрет самооценки и повторной
оценки, окно скрытия оценок (по умолчанию 48 часов) настраивается.

**Модерация.** Личный blacklist организатора (нельзя записаться или попасть в резерв), жалобы на
пользователей и игры, очередь модерации, решения (предупреждение/ограничение/временная и постоянная
блокировка/отмена игры), `AuditLog` на каждое действие.

**Подписки и права.** Модель `SubscriptionPlan → PlanEntitlement → Entitlement` + `Subscription` и
`SubscriptionUsage` (лимиты). Права `CREATE_GAME`, `CREATE_RECURRING_GAME`, `ADVANCED_SEARCH`,
`ADVANCED_STATISTICS` проверяются на сервере при каждом действии. Free: просмотр/поиск/запись;
Premium: создание и организация игр.

**Оплата подписки (заменяемый провайдер).** Checkout проходит через интерфейс `IPaymentGateway`;
в демо подключён `SimulatedPaymentGateway` (`Payments:Provider=Simulated`), который имитирует
внешний платёжный сервис без реального списания. Флоу Premium: «Подключить» → checkout создаёт
подписку `Pending` и платёж → открывается страница-симулятор оплаты (GroupPay, демо-карта) →
«Оплатить» переводит подписку в `PendingApproval` → администратор подтверждает оплату, и подписка
становится `Active` с выдачей прав (либо отклоняет — `Cancelled`). До подтверждения администратором
права не действуют. Реальный сервис (ЮKassa, Stripe, Google Play) подключается новой реализацией
интерфейса в `PaymentsModule`, без изменения обработчиков и API; идемпотентный
`POST /api/billing/webhook` уже поддерживается.
В **Production** предусмотрен внешний реальный провайдер (симулятор запрещён). Пока конкретный
сервис не выбран и не подключён — временный режим `Payments:Provider=Disabled`: онлайн-оплата
недоступна, подписки активирует администратор вручную (ADR-0004).

**Ручное управление подписками (админ).** Администратор активирует подписку пользователю без оплаты
(срок в месяцах), приостанавливает (статус `Suspended` — права не действуют), возобновляет и удаляет
её; модератору эти действия запрещены (403), каждое действие пишется в `AuditLog`.
API: `/api/admin/subscriptions/*`, UI — раздел «Подписки» и карточка пользователя в админ-панели.

**Площадки и бронирование.** Организатор ведёт личные залы (видны только ему), а сервер не даёт создать или перенести игру на зал, где уже есть игра в пересекающееся время (409 VENUE_TIME_CONFLICT). Личный зал нельзя использовать в чужой игре.

**Уведомления.** In-app уведомления по всем ключевым событиям, настройки по типам и каналам,
асинхронная отправка push через Expo с ретраями. Организатор получает уведомления о каждой записи
и отмене участия; уведомление содержит `data.gameId`, и колокольчик (веб и мобильный) открывает
карточку именно той игры, к которой относится событие.

**Изменение и отмена игры.** Организатор редактирует игру до начала: время, площадку, цену, лимит участников, описание; изменения фиксируются в истории и уведомляют весь основной состав и резерв (GameChanged), отмена — GameCancelled с переходом в карточку игры.

**Админ-панель.** Dashboard с метриками и графиками, пользователи (роли, статусы, сессии),
игры и шаблоны, жалобы, блокировки, подписки и тарифы, справочники, журнал уведомлений и рассылка,
системные настройки, статистика, AuditLog. Доступ по ролям Moderator/Administrator.

**Фоновые задачи (Quartz.NET).** Генерация экземпляров шаблонов, напоминания за 24, 12 и 3 часа
(12-часовое уведомление приходит записанному игроку заранее), переходы статусов игр, открытие окна
рейтингов, доставка push с ретраями. Часы напоминаний настраиваются (`notifications.reminder_hours`).
Обоснование выбора — [`docs/adr/0001-background-jobs-quartz.md`](docs/adr/0001-background-jobs-quartz.md).

## Логотип и брендинг

Единый логотип Group Games используется в обоих клиентах:

* веб-панель: `apps/admin-web/public/brand/` — `logo-64/192/512.png`, `favicon-32.png`,
  `apple-touch-icon.png`, `manifest.webmanifest`; встроен в сайдбар, экран входа, загрузочный экран
  и favicon;
* мобильный клиент: `apps/mobile/assets/` — `icon.png` (1024), `adaptive-icon.png` (Android),
  `splash-icon.png`, `logo.png`, `favicon.png`; используется как иконка приложения, splash,
  шапка экранов авторизации и брендинг онбординга;
* сборка мобильного клиента — **только вручную**: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-apk.ps1`
  (см. раздел «Сборка APK для установки на телефон»).

## Архитектура и документация

| Документ | Содержание |
|---|---|
| [`Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v4.md`](Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v4.md) | актуальное единое ТЗ v4.0: требования, режимы запуска, реестр замечаний и дополнений |
| [`docs/LOAD_TESTING.md`](docs/LOAD_TESTING.md) | нагрузочная имитация ≈1000 пользователей: запуск, отчёт, ограничения |
| [`docs/DEPLOYMENT.md`](docs/DEPLOYMENT.md) | публикация в Production: backend, web, БД, Android AAB, Google Play, откат |
| [`docs/DEPLOYMENT_TEST_PROD_AEZA.md`](docs/DEPLOYMENT_TEST_PROD_AEZA.md) | Test + Production на одном VPS Ubuntu 26.04 (aeza.net): первый вход без SSH 22, nginx, две БД, systemd, TLS, миграции |
| [`docs/DEPLOYMENT_NO_SSH_AEZA.md`](docs/DEPLOYMENT_NO_SSH_AEZA.md) | Развёртывание без SSH: консоль Aeza + HTTPS-релизы (GitHub Releases/S3), deploy-release.sh, Test и Production |
| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | слои, диаграммы, ключевые сценарии, безопасность, эксплуатация |
| [`docs/API.md`](docs/API.md) | каталог REST-эндпоинтов, форматы DTO и ошибок |
| [`docs/ER_DIAGRAM.md`](docs/ER_DIAGRAM.md) | ER-диаграмма PostgreSQL (Mermaid) |
| [`docs/DATABASE.md`](docs/DATABASE.md) | таблицы, ключи, индексы, ограничения, правила удаления |
| [`docs/BUSINESS_RULES.md`](docs/BUSINESS_RULES.md) | бизнес-правила и точки их принудительного применения |
| [`docs/openapi.json`](docs/openapi.json) | снимок OpenAPI-контракта для генерации клиентских типов |
| [`docs/adr/`](docs/adr) | архитектурные решения |
| [`AGENTS.md`](AGENTS.md) | правила разработки в репозитории |

Принятые технологические решения зафиксированы ТЗ: ASP.NET Core 10, EF Core, **только PostgreSQL**
(SQLite запрещён на любом уровне), React + TypeScript, React Native + Expo, REST/JSON + OpenAPI,
JWT + refresh-токены, Quartz.NET для фоновых задач, xUnit для тестов.

## Тесты и качество

Нагрузочное тестирование: `node scripts/loadtest/simulate.mjs` (1000 пользователей, Test-контур) — результат **PASS** в [`docs/LOAD_TEST_REPORT.md`](docs/LOAD_TEST_REPORT.md).

- `tests/GroupGame.UnitTests` — доменные правила (очередь, дедлайны, повторы с DST, статусы,
  валидаторы, entitlements) без БД.
- `tests/GroupGame.IntegrationTests` — `WebApplicationFactory<Program>` + реальная PostgreSQL:
  auth-флоу, каталог, entitlement-проверки, конкурентная запись за последнее место, продвижение из
  резерва, запреты (дубль, blacklist, отменённая игра), идемпотентная генерация шаблонов,
  посещаемость/рейтинги, модерация, архитектурные ограничения (нет SQLite, чистый Domain).
- CI — [`.github/workflows/ci.yml`](.github/workflows/ci.yml): restore → build → unit → integration
  (PostgreSQL-сервис) → проверка отсутствия pending-миграций → сборка admin-web → typecheck/jest mobile
  → guard «SQLite запрещён».

## Структура репозитория

```
GroupGame.sln
Directory.Build.props / Directory.Packages.props    # net10.0, закреплённые версии пакетов
src/
  GroupGame.Domain/         сущности, enum'ы, бизнес-правила (без зависимостей)
  GroupGame.Application/    абстракции, DTO, валидаторы, use-case handlers
  GroupGame.Infrastructure/ EF Core, миграции, JWT, пароли, push, Quartz
  GroupGame.Api/            Program.cs, endpoints, middleware, OpenAPI, seed
tests/
  GroupGame.UnitTests/
  GroupGame.IntegrationTests/
apps/
  admin-web/                React + TypeScript + Vite
  mobile/                   React Native + Expo
docs/                       архитектура, ER, API, правила, ADR
scripts/                    build.ps1, test.ps1, db.ps1, run-api.ps1, smoke.ps1, export-openapi.ps1
```

## Результаты проверки (актуальные)

| Проверка | Результат |
|---|---|
| Сборка решения (`dotnet build`, .NET 10) | 0 ошибок, 0 предупреждений |
| HTTPS-only (`scripts/verify-https.mjs`) | HTTP-листенеры закрыты, API/веб/Expo-web только по HTTPS |
| Карта площадок (`scripts/verify-map.mjs`) | выбор точки, геокодирование адреса, карта в игре/админке |
| Темы, город каталога, Premium-залы (`scripts/verify-theme.mjs`) | светлая/тёмная/системная тема, город из профиля, 403 для Free-залов |
| Unit-тесты backend (`tests/GroupGame.UnitTests`) | **369 / 369** зелёные |
| Integration-тесты (`tests/GroupGame.IntegrationTests`, реальная PostgreSQL) | **226 / 226** зелёные |
| Сквозной smoke по живому API (`scripts/smoke.ps1`) | **19 / 19** шагов PASS |
| Веб-приложение: `npm run build` + `npm test` | сборка OK, **97 / 97** тестов |
| Mobile: `npx tsc --noEmit` + `npm test` | типы без ошибок, **52 / 52** теста |
| OpenAPI | 93 пути, снимок в `docs/openapi.json` |
| Схема БД | 2 миграции (`InitialCreate`, `AddPersonalVenues`), 31 таблица + `__EFMigrationsHistory` |
| Проверено вживую | веб-кабинет игрока (каталог, запись/отмена, создание игры, профиль, подписка), админ-разделы, блокировки, жалобы, аудит |

Проверенные вживую сценарии (smoke): вход, каталог с пагинацией, создание игры с Premium,
карточка игры, запись `Main`, повторная запись → `409 ALREADY_JOINED`, отмена участия,
список участников, уведомления, админ-дашборд и пользователи, создание игры без entitlement → `403`,
отмена игры организатором, запись в отменённую игру → `422 GAME_NOT_JOINABLE`, выход (`logout`).
## Веб-кабинет игрока

Обычный пользователь (роль `User`) работает в том же веб-приложении, что и администратор:
после входа он попадает в `/play`, а не в админку. Разделы кабинета:

| Маршрут | Возможности |
|---|---|
| `/play` | каталог игр: поиск, фильтры (спорт, город, даты, «только бесплатные»), сортировка, пагинация |
| `/play/games/:id` | карточка игры, участники и резерв, запись/отмена участия, отмена своей игры организатором, отметка посещаемости, оценки |
| `/play/my-games` | мои игры: предстоящие/прошедшие, «я игрок» / «я организатор» |
| `/play/create` | создание игры (по entitlement `CREATE_GAME`; без Premium — экран апгрейда) |
| `/play/notifications` | in-app уведомления, отметки о прочтении |
| `/play/profile` | личные данные, город, телефон, виды спорта и уровни, статистика, полученные оценки |
| `/play/subscription` | тарифы, текущая подписка, активация (тестовая оплата), отключение автопродления |
| `/play/settings` | настройки уведомлений: общие переключатели + матрица по типам событий |

Панель администратора осталась за модераторами и администраторами (`/admin/**`): роут-гард
показывает игроку 403, а backend независимо проверяет права на каждом endpoint. Модератор может
переключаться между кабинетом и панелью из меню профиля.

Вход в кабинет: `player1@groupgame.local / Player123!` (Premium-организатор) или
`player2@groupgame.local / Player123!` (бесплатный тариф, видит апгрейд при создании игры).

Игрок также может отправлять и просматривать оценки после завершения игры; период взаимного
оценивания и видимость определяет сервер (`docs/BUSINESS_RULES.md`, R30–R34).
## Языки интерфейса: русский, кыргызский, английский

Веб-приложение и мобильный клиент полностью локализованы на **ru / ky / en**: меню, формы, статусы,
ошибки, пустые состояния, уведомления. Переключатель языка:

* **веб** — в шапке (селектор `Русский / Кыргызча / English`) и на экране входа; выбор сохраняется
  в браузере и в профиле пользователя (`PUT /api/users/me {preferredLanguage}`), после смены страница
  перерисовывается;
* **мобильный** — «Настройки → Язык интерфейса», выбор хранится в AsyncStorage и в профиле.

Серверная локализация:
* язык получателей уведомлений берётся из `User.PreferredLanguage` — in-app уведомления создаются
  на языке пользователя (шаблоны по типу события + параметры: название игры, участник, позиция в резерве);
* ошибки API локализуются по заголовку `Accept-Language` (клиенты отправляют его автоматически):
  `title` остаётся machine-readable кодом, `detail` — на выбранном языке;
* язык профиля валидируется (`ru`, `ky`, `en`, допускаются региональные варианты `en-US` и т.п.).

Ограничения: названия видов спорта/городов/площадок и имена пользователей — это данные, они не
переводятся; детальные сообщения валидации полей (FluentValidation) пока остаются на русском.
## Скриншоты интерфейса

Панель администратора проверена в headless-браузере (Playwright) на живом API — **0 ошибок
страницы, 0 ошибок консоли, 0 неуспешных запросов** на всех 14 разделах и карточках.
Полный набор — в [`docs/screenshots/`](docs/screenshots), воспроизведение —
`node scripts/verify-admin-ui.mjs`.

### Dashboard
![Dashboard](docs/screenshots/01-dashboard.png)

### Пользователи
![Пользователи](docs/screenshots/02-users.png)

### Пользователи — подписка

![Подписка в таблице пользователей](docs/screenshots/54-web-users-subscription.png)

### Игры
![Игры](docs/screenshots/03-games.png)

### Жалобы и модерация
![Жалобы](docs/screenshots/05-complaints.png)

### Карточка игры
![Карточка игры](docs/screenshots/16-game-detail.png)
### Публичный профиль организатора

![Профиль организатора в режиме просмотра](docs/screenshots/64-web-public-organizer-profile.png)

### Регистрация игрока (веб)

![Страница регистрации](docs/screenshots/63-web-registration.png)

### Кабинет игрока
![Каталог игр](docs/screenshots/20-player-catalog.png)

![Карточка игры](docs/screenshots/22-player-game-participation.png)

![Мои игры](docs/screenshots/23-player-my-games.png)

![Профиль игрока](docs/screenshots/24-player-profile.png)
### Универсальный каталог и события

![Каталог: формат «Отдых»](docs/screenshots/55-web-catalog-leisure.png)

![Пикник: описание Markdown и фото площадки](docs/screenshots/56-web-leisure-detail.png)

![Участники: фото, уровень, надёжность](docs/screenshots/57-web-participants-info.png)

![Мобильный каталог: форматы](docs/screenshots/58-mobile-catalog-universal.png)

### Галерея фото площадки

![Несколько фото площадки и обложка](docs/screenshots/59-web-game-gallery.png)

![Полноэкранный просмотр фото](docs/screenshots/60-web-game-gallery-fullscreen.png)

![Мобильная галерея фото площадки](docs/screenshots/61-mobile-game-gallery.png)

![Полноэкранный просмотр со стрелками на мобильном](docs/screenshots/62-mobile-game-gallery-fullscreen.png)

### Каталог игр на карте

![Вкладка «На карте» — игры из результата поиска на карте площадок](docs/screenshots/51-web-catalog-map-tab.png)

![Выбор маркера — карточка игры](docs/screenshots/52-web-catalog-map-selected.png)

### Личные залы и бронирование времени
![Мои площадки](docs/screenshots/36-web-my-venues.png)

![Конфликт времени на площадке](docs/screenshots/38-web-venue-conflict.png)

![Редактирование игры](docs/screenshots/39-web-edit-game.png)
### HTTPS

![HTTPS-дашборд](docs/screenshots/46-web-https-dashboard.png)

### Вход в Production (без демо-доступов)

![Страница входа в Production](docs/screenshots/53-web-login-production.png)
### Карта площадок

![Выбор точки на карте](docs/screenshots/47-web-map-picker.png)

![Площадка на карте](docs/screenshots/49-web-venue-map-modal.png)

![Карта в карточке игры](docs/screenshots/50-web-game-venue-map.png)

Карта общая для кабинета игрока и админки (`MapView` + `MapPickerModal`): координаты хранятся
в площадке (`latitude`/`longitude`), форма создания/редактирования зала позволяет поставить метку
кликом, а карточки игр и списки площадок показывают кнопку «Показать на карте». Настройки прокси —
секция `Map` в `appsettings.json` (`TileUrlTemplate`, `MinZoom`/`MaxZoom`, `CacheDirectory`,
`TimeoutSeconds`); для работы в корпоративной сети backend берёт `HTTPS_PROXY` из окружения
(см. `scripts/run-api.ps1` / `.local/start-api.ps1`).
### Темы оформления

Тема выбирается в шапке (и на экране входа): **как в системе**, светлая или тёмная. Выбор хранится
в браузере и применяется без перезагрузки; в режиме «как в системе» интерфейс следит за темой ОС.
Тёмная тема — это те же CSS-переменные дизайн-системы (`data-theme` на `<html>`), поэтому она
работает во всех разделах: кабинет игрока, админка, карта, таблицы и формы.

![Тёмная тема](docs/screenshots/54-web-dark-catalog.png)

![Светлая тема](docs/screenshots/55-web-light-catalog.png)

### Premium-залы и город каталога

- Личные залы организатора, как и создание игр, доступны только с подпиской **Premium**
  (entitlement `CREATE_GAME`): Free-пользователь видит предложение оформить подписку, а сервер
  отвечает `403 ENTITLEMENT_REQUIRED` на попытку создать зал.
- Каталог игр по умолчанию фильтруется по городу из профиля пользователя («Показаны игры в вашем
  городе: …»); город можно сменить фильтром или в профиле.

![Premium-залы](docs/screenshots/56-web-venues-premium.png)

### Многоязычность

![Английский интерфейс](docs/screenshots/40-web-en-dashboard.png)

![Кыргызский интерфейс](docs/screenshots/42-web-ky-player.png)

![Мобильный клиент на английском](docs/screenshots/44-mobile-en-settings.png)

## Ограничения и следующий этап

- Реальные платежи (Google Play Billing, Apple IAP, web) не подключены: в MVP работает симулятор платёжного сервиса (заменяется через `IPaymentGateway`), а тарифы и подписки
  администрируются/активируются тестовым checkout, точки интеграции (`Provider`, `ExternalId`,
  webhook, `SubscriptionUsage`) уже в модели.
- Push-уведомления в локальном окружении работают в режиме no-op без `Push__ExpoAccessToken`;
  in-app уведомления полностью функциональны.
- Горизонтальное масштабирование фоновых задач потребует перевода Quartz на `AdoJobStore`
  (PostgreSQL) — код задач не меняется.
- Телефон/OTP-аутентификация предусмотрена архитектурно (поле `PhoneNumber`, отдельные токены), но
  не включена в MVP.
