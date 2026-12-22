# AGENTS.md — рабочий контракт для команды разработки Group Game

Этот файл обязателен к прочтению перед любой задачей. Он описывает структуру репозитория,
границы ответственности, окружение, команды сборки и принятые соглашения. Источник требований —
`Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v4.md` (ТЗ v4.0, актуальное; v3.0 — архив). При конфликте: ТЗ → этот файл → остальное.

## 1. Что строим

Group Game — платформа групповых спортивных игр (первый спорт: волейбол).
Три приложения в одном монорепозитории:

| Приложение | Технологии | Папка |
|---|---|---|
| Backend REST API | ASP.NET Core / C# / **.NET 10**, EF Core, PostgreSQL | `src/` |
| Веб-приложение (игрок + админ) | React + TypeScript + Vite | `apps/admin-web/` |
| Мобильный клиент | React Native + Expo + TypeScript | `apps/mobile/` |
| Тесты | xUnit (unit + integration против реальной PostgreSQL) | `tests/` |

**Жёсткие запреты из ТЗ:** никакого SQLite (ни пакетов, ни строк в конфигах); клиенты не ходят
в БД напрямую; сервер — единственный источник истины; секреты/пароли/refresh-токены не хранятся
в открытом виде; права проверяются только на сервере.

## 2. Структура и границы ответственности

```
GroupGame.sln
Directory.Build.props / Directory.Packages.props   (net10.0, pinned package versions)
docs/            архитектура, ER, API, правила, ADR, инструкции
scripts/         build.ps1, test.ps1, db.ps1, run-api.ps1
src/GroupGame.Domain/           сущности, enum'ы, value objects, доменные правила (без зависимостей)
src/GroupGame.Application/     абстракции, DTO, валидаторы, use-case handlers
src/GroupGame.Infrastructure/  EF Core DbContext + конфигурации + миграции, JWT, пароли, push, jobs
src/GroupGame.Api/             Program.cs, endpoints, middleware, auth policies, OpenAPI, seed
tests/GroupGame.UnitTests/         доменные и прикладные тесты (без БД)
tests/GroupGame.IntegrationTests/  API + PostgreSQL (WebApplicationFactory)
apps/admin-web/    React+TS+Vite SPA
apps/mobile/       Expo React Native приложение
```

Правила слоёв:
* `Domain` ни от чего не зависит. Никаких EF/ASP.NET атрибутов в сущностях.
* `Application` зависит от `Domain`. Handlers работают через `IAppDbContext` и абстракции.
* `Infrastructure` реализует абстракции `Application` (EF Core, JWT, хеши, push, Quartz).
* `Api` только композиция: endpoints, middleware, DI, конфигурация.
* Клиенты не дублируют серверные контракты вручную — типы берутся из `docs/openapi.json`.

## 3. Окружение этой машины (важно)

* .NET SDK 10.0.401 закреплён в `global.json`. Пакеты кэшируются в `.nuget-packages/`,
  `DOTNET_CLI_HOME=.dotnet-home`; это уже настроено в `scripts/_env.ps1`.
* Корпоративный прокси обязателен для NuGet/npm. Креды лежат в `.local/proxy.env`
  (git-ignored) и подхватываются `scripts/_env.ps1`.
* Рабочая PostgreSQL — локальная служба PostgreSQL 14 на `localhost:5432`
  (пользователь `postgres`, базы `GroupeGameBase` — приложение, `GroupeGame_test` — интеграционные тесты;
  строка подключения и пароль задаются через переменные окружения / git-ignored `.local/db.env`;
  `scripts/_env.ps1` подхватывает его, а `appsettings*.json` не содержит секретов). Проверить:
  `Test-NetConnection 127.0.0.1 -Port 5432`. Альтернатива без службы — `scripts\db.ps1` (свой кластер
  на порту 55432) или `docker-compose.yml` для других окружений.
* **HTTPS-only.** Все сервисы работают только по TLS: API — `https://127.0.0.1:5443`,
  веб-приложение — `https://127.0.0.1:5173`, мобильный клиент в браузере — `https://127.0.0.1:8082`
  (Metro держится на локальном `http://127.0.0.1:8081` и проксируется `scripts/https-proxy.mjs`).
  Dev-сертификат: `powershell -File scripts\certs.ps1` (PFX в `.local\certs`, добавляется в доверенные).
  HTTP-листенеры не запускаются; Kestrel отдаёт HSTS и редирект на HTTPS.
  CORS разрешает только https-origin клиентов.
* Сессия работает в режиме **danger-full-access**: сборки, тесты, npm и PostgreSQL доступны напрямую,
  подтверждения не запрашиваются. Всё равно не выходи за пределы папки проекта.
* **Параллельная работа:** сборки и тесты запускать только через `scripts/build.ps1` и
  `scripts/test.ps1` — они берут глобальный мьютекс, чтобы агенты не бились за `obj/`.
* Windows PowerShell 5.1 (`powershell`, не `pwsh`); execution policy запрещает скрипты, запускать
  через `powershell -NoProfile -ExecutionPolicy Bypass -File ...`.
* Git-операции записи (commit/push) выполняет только Lead в конце; агенты не коммитят.

### Команды

```powershell
# поднять/проверить локальную PostgreSQL (идемпотентно)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\db.ps1

# сборка и тесты (берут глобальный мьютекс)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1 -Unit
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1 -Integration -Filter "FullyQualifiedName~JoinGame"

# миграции
dotnet ef migrations add <Name> -p src/GroupGame.Infrastructure -s src/GroupGame.Api
dotnet ef database update -p src/GroupGame.Infrastructure -s src/GroupGame.Api

# API: https://127.0.0.1:5443 (HTTPS-only), Scalar UI /scalar, OpenAPI /openapi/v1.json, health /health/ready
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\certs.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-api.ps1
```

Сборка идёт одним узлом MSBuild (`-m:1`, без shared compilation) — это требование окружения.

## 4. Соглашения backend

* Файл-скоупленные namespace, `nullable enable`, `record` для DTO, `async/await` + `CancellationToken`
  во всех I/O-методах, никаких `.Result`/`.Wait()`.
* Сущности: `Guid Id` (UUID), `CreatedAt/UpdatedAt` в UTC (`DateTimeOffset`), деньги —
  `decimal(12,2)` + `Currency` (ISO 4217), время — UTC + отдельный `TimeZoneId` (IANA).
* Ошибки: `AppException(code, status, message)` / `DomainException`; единый обработчик отдаёт
  RFC 7807 ProblemDetails `{type,title,status,detail,errors?,traceId}`. Не отдавать 500 на ожидаемых
  бизнес-ошибках.
* Пагинация: `?page=1&pageSize=20` (pageSize ≤ 100), ответ
  `{items:[],page,pageSize,totalCount,totalPages}` — используем `PagedResult<T>`.
* Enum'ы сериализуются строками в PascalCase (`"Open"`, `"InProgress"`, `"Active"`) — так же, как в docs/API.md и клиентах; JSON — camelCase. Ключи словарей (например `perType` в настройках уведомлений) — тоже PascalCase именами enum.
* Авторизация policy-based: `.RequireAuthorization("RequireUser" | "RequireModerator" |
  "RequireAdministrator")`. Entitlements (`CREATE_GAME` и т.п.) проверяются в handler'ах через
  `IEntitlementService`, а не в UI.
* Любое действие администратора/модератора пишет `AuditLog` через `IAuditLogger`.
* Транзакционная бизнес-логика (Join/Leave/promotion/templates/payments) обязана быть устойчивой
  к гонкам: `IUnitOfWork.BeginTransactionAsync()` + `AcquireGameLockAsync(gameId)` (advisory lock),
  уникальные индексы в БД. Никогда «проверил-потом-записал» без блокировки.
* Идемпотентность — уникальными ключами (`(GameId,UserId)`, `(TemplateId,StartDateTimeUtc)` и т.п.).
* Регистрация: каждый модуль реализует `IDependencyModule`, endpoint-класс — `IEndpointGroup`;
  оба сканируются автоматически. **Модули в Program.cs не регистрируются**; в Program.cs допустимы
  только изменения middleware-конвейера (HTTPS/HSTS, exception handler, CORS, auth).
* **CQRS** (ADR-0002): каждая мутация — `ICommand`/`ICommand<TResult>`, каждое чтение — `IQuery<TResult>`;
  обработчики реализуют `ICommandHandler<…>`/`IQueryHandler<…>` и регистрируются автоматически
  `CqrsModule`. Endpoints только отправляют команду/запрос через `ICommandDispatcher`/`IQueryDispatcher`
  и не содержат бизнес-логики; валидация — в обработчике. «Сервисы»-смеси чтения/записи запрещены;
  общие хелперы — статические классы внутри фичи. Контракты: `src/GroupGame.Application/Cqrs/`.

### Точки расширения (созданы Lead'ом)

```
GroupGame.Domain/Entities/            все сущности + Domain/Rules/* (чистые правила)
GroupGame.Application/Abstractions/   IAppDbContext, IUnitOfWork, ICurrentUser, IClock, IAuditLogger,
                                      ISystemSettings, IEntitlementService, INotificationService,
                                      IPushSender, IEmailSender, IFileStorage, IJwtTokenService, ...
GroupGame.Application/Common/         PageQuery, PagedResult<T>, AppException, ErrorCodes
GroupGame.Application/Cqrs/           ICommand/IQuery + ICommandHandler/IQueryHandler + диспетчеры + авторегистрация
GroupGame.Api/Endpoints/              IEndpointGroup + MapApiGroup(segment)
GroupGame.Api/Infrastructure/         ServiceRegistration (auth policies, rate limiting, OpenAPI, JSON)
```

## 5. Соглашения frontend

Веб-приложение (`apps/admin-web`) — одно SPA с двумя зонами:

* `/play/**` — кабинет игрока: каталог, запись/отмена, создание игры, профиль, уведомления,
  подписка. Доступен любой авторизованной роли, включая `User`.
* `/admin/**` — панель администратора: только `Moderator`/`Administrator`, управление
  платформой — только `Administrator`.

После входа staff попадает в `/admin/dashboard`, игрок — в `/play`. Роут-гарды показывают 403,
backend независимо проверяет права на каждом endpoint.

**Языки интерфейса:** русский (`ru`), кыргызский (`ky`), английский (`en`). Веб: строки в
`src/i18n/ru.ts` (вложенный источник) и `src/i18n/locales/{en,ky}.ts` (плоские каталоги 1:1 по ключам).
Мобильный: `src/i18n/ru.ts` + `src/i18n/locales/{en,ky}.ts` (+`*Functions` для параметризованных строк).
Новые строки добавляются во все три языка; тесты `locales.test.ts` проверяют паритет ключей.
Сервер локализует уведомления по `User.PreferredLanguage`, а ошибки — по `Accept-Language`.

* TypeScript strict, без `any` в публичных API слоя.
* Данные — только через `src/api/*`: fetch-обёртка с Bearer, авто-refresh на 401, единый разбор
  ProblemDetails.
* Состояние: React Query + локальные хуки; без ручных глобальных сторов там, где хватает кэша.
* Дизайн-система сине-белая, единая для админки и мобильного клиента:
  primary `#2563EB`, primary-dark `#1D4ED8`, primary-50 `#EFF6FF`, ink `#0F172A`,
  muted `#64748B`, line `#E2E8F0`, surface `#FFFFFF`, bg `#F8FAFC`,
  success `#16A34A`, warning `#F59E0B`, danger `#DC2626`; радиусы 12/16 px, мягкие тени,
  шрифт Inter/system, заголовки 600–700.
* Обязательные состояния каждого экрана: skeleton, пусто, ошибка (+retry), успех.
* Доступность: контраст ≥ 4.5:1, focus-visible, aria-label у иконочных кнопок, тап ≥ 44 px.
* Локализация: русский/кыргызский/английский (по умолчанию русский), строки — только в словарях `src/i18n`, не в компонентах.
* Карта площадок — собственный лёгкий tile-слой (`MapView`): тайлы OSM проксирует backend
  (`GET /api/map/tiles/{z}/{x}/{y}`, анонимный, кэш в памяти/на диске, `Map:*` в appsettings).
  Клиенты не обращаются к OSM напрямую. Формы зала используют `MapPickerModal` (клик → `lat/lng`),
  карточки игры и площадки — `MapModal`; мобильный клиент открывает системную карту через `Linking`.
* Темы оформления: `ThemeProvider`/`data-theme` на `<html>` + `styles/theme.css` (тёмные значения CSS-переменных);
  переключатель «как в системе / светлая / тёмная» в шапке и на входе, выбор в localStorage. Новые компоненты
  верстаются только на CSS-переменных, без захардкоженных светлых фонов.
* Геокодирование адресов — только через backend (`/api/map/geocode`, Nominatim за прокси, кэш): клиенты не ходят
  в Nominatim напрямую. Личные залы создаются только с entitlement `CREATE_GAME` (Premium), проверка на сервере.
  Каталог игр по умолчанию фильтруется по `User.CityId` из профиля.
* Мобильные токены — только `expo-secure-store`; пользовательские настройки — AsyncStorage.

## 6. Тестирование

* Unit: доменные правила (статус набора, FIFO-очередь, дедлайны, рейтинг, entitlements), валидаторы.
  Без БД, быстрые.
* Integration: `WebApplicationFactory<Program>` + реальная PostgreSQL (`groupgame_test`), схема
  пересоздаётся/чистится, тесты изолированы. Обязательно: auth-флоу; создание игры без entitlement
  (403) и с entitlement; конкурентный join за последнее место (ровно один Main); отмена Main →
  ровно одно продвижение из Waitlist; запрет дубля участия/blacklist/записи в отменённую игру;
  идемпотентная генерация шаблона.
* Каждый агент прогоняет тесты своего среза перед сдачей и прикладывает результат в отчёт.
* SQLite не должен появляться в `PackageReference` и `appsettings*.json` — проверяется
  `ArchitectureTests` в IntegrationTests.

## 7. Definition of Done

1. `scripts/build.ps1` зелёный.
2. Тесты добавлены и зелёные.
3. Миграция EF Core создана/обновлена и применяется на пустой БД.
4. `docs/API.md` обновлён, если менялся контракт.
5. Отчёт: что сделано, файлы, как запустить, результат тестов, известные ограничения.
