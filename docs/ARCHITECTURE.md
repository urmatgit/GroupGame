# Архитектура Group Game

Документ описывает принятую архитектуру платформы групповых спортивных игр: backend на
ASP.NET Core (.NET 10), PostgreSQL, веб-панель администратора и мобильный клиент Expo.
Требования — `Docs_source/Group_Game_Единое_ТЗ_для_ИИ_v4.md` (актуальное ТЗ; v3.0 — архив).

## 1. Общая картина

```mermaid
flowchart LR
    subgraph Clients["Клиенты"]
        M["Mobile<br/>React Native + Expo<br/>(iOS / Android)"]
        A["Admin Web<br/>React + TypeScript + Vite"]
    end

    subgraph Backend["Backend: ASP.NET Core (.NET 10)"]
        API["GroupGame.Api<br/>endpoints, auth, OpenAPI,<br/>rate limiting, ProblemDetails"]
        APP["GroupGame.Application<br/>use-case handlers, DTO,<br/>валидаторы, абстракции"]
        DOM["GroupGame.Domain<br/>сущности, enum'ы,<br/>бизнес-правила (чистые)"]
        INF["GroupGame.Infrastructure<br/>EF Core, JWT, пароли,<br/>push, Quartz jobs"]
        JOBS["Фоновые задачи<br/>Quartz.NET"]
    end

    DB[("PostgreSQL 16<br/>единственная БД")]
    PUSH["Expo Push Service<br/>(FCM / APNs)"]
    MAIL["Провайдер e-mail<br/>(SMTP, stub в dev)"]

    M -->|REST/JSON + JWT| API
    A -->|REST/JSON + JWT| API
    API --> APP --> DOM
    APP --> INF
    API --> INF
    INF -->|EF Core / Npgsql| DB
    JOBS -->|EF Core| DB
    JOBS --> PUSH
    INF --> MAIL
```

Клиенты **никогда** не обращаются к БД напрямую: единственная точка входа — REST API, сервер —
источник истины для пользователей, игр, подписок, очередей, посещаемости и рейтингов.

## 2. Слои и зависимости

| Проект | Назначение | Зависимости |
|---|---|---|
| `GroupGame.Domain` | сущности, enum'ы, доменные правила (`Rules/*`) | нет |
| `GroupGame.Application` | абстракции (`IAppDbContext`, `IUnitOfWork`, `ICurrentUser`…), DTO, FluentValidation, use-case handlers | Domain, EF Core (только модели `DbSet`) |
| `GroupGame.Infrastructure` | EF Core DbContext + конфигурации + миграции, JWT, PBKDF2-хеширование паролей, settings, audit, push, Quartz | Application, Domain, Npgsql, Quartz |
| `GroupGame.Api` | endpoints, middleware, auth policies, OpenAPI, seed, композиция DI | все |
| `tests/*` | unit (доменные правила) и integration (API + реальная PostgreSQL) | см. проекты |

Осознанные отклонения от «чистого» Clean Architecture (задокументированы для ревью):

1. **`Application` ссылается на EF Core.** Handlers используют `DbSet<T>` и LINQ напрямую. Это
   вертикально-срезовый подход: меньше церемоний, полный доступ к транзакциям/блокировкам, при этом
   `Domain` остаётся полностью независимым. Альтернатива (репозитории на каждую сущность) добавила
   бы ~30 интерфейсов без практической выгоды.
2. **Регистрация через сканирование сборок.** Каждая фича реализует `IDependencyModule` (DI) и
   `IEndpointGroup` (маршруты). `Program.cs` — стабильная точка композиции, не редактируется при
   добавлении новых функций; это позволило нескольким разработчикам работать параллельно.

## 3. Ключевые сценарии

### 3.1 Запись на игру и резервная очередь (критический)

```mermaid
sequenceDiagram
    participant C as Клиент
    participant API as API /api/games/{id}/join
    participant H as JoinGameHandler
    participant UoW as IUnitOfWork
    participant DB as PostgreSQL

    C->>API: POST join (JWT)
    API->>H: Проверить пользователя/игру/blacklist
    H->>UoW: BeginTransactionAsync
    H->>DB: pg_advisory_xact_lock(hash(GameId))
    H->>DB: SELECT участников игры
    alt есть свободное место
        H->>DB: INSERT GameParticipant (Main)
        H->>DB: UPDATE Game.Status = Full/Open
    else мест нет
        H->>DB: INSERT GameParticipant (Waitlist, QueuePosition = max+1)
    end
    H->>DB: INSERT GameParticipantHistory + Notification
    H->>UoW: CommitAsync
    H-->>C: 201 ParticipationDto
```

Защита от гонок: транзакция + advisory-блокировка по игре + уникальный индекс `(GameId, UserId)`.
Два одновременных запроса на последнее место: один получает `Main`, второй — `Waitlist`;
при конфликте уникального индекса клиент получает `409 ALREADY_JOINED`.

### 3.2 Отмена участия и продвижение из резерва

1. Проверка дедлайна (`CancellationDeadlineHours`, по умолчанию 3 ч из системных настроек).
2. В той же транзакции: `Main` → `Cancelled`; первый по `QueuePosition` (пропуская blacklist
   организатора) → `Main`; остальные позиции пересчитываются (`NormalizeQueuePositions`).
3. Каждое изменение статуса — запись в `GameParticipantHistory` + in-app уведомление
   (`PromotedFromWaitlist`), push ставится в очередь на асинхронную отправку.

### 3.3 Повторяющиеся игры

`GameTemplate` описывает правило (`Daily`, `Weekly`, `SelectedDays`), локальное время начала и IANA
часовой пояс. `RecurrenceRules.EnumerateStartTimes` детерминированно вычисляет даты в локальной зоне
и конвертирует их в UTC с учётом перехода на летнее/зимнее время. Фоновая задача каждый час
создаёт отсутствующие экземпляры; повторный запуск не создаёт дублей благодаря уникальному индексу
`(TemplateId, StartDateTimeUtc) WHERE TemplateId IS NOT NULL`.

### 3.4 Оценки и отзывы

Оценка доступна только участникам игры после `Completed`, окно скрытия (`RatingsOpenAt`,
по умолчанию 48 ч из настроек) не даёт увидеть оценку до раскрытия — защита от ответных действий.
Уникальность `(GameId, FromUserId, ToUserId)` исключает повторную оценку и самооценку.

## 4. Модель безопасности

* **Аутентификация.** JWT access token (15 мин) + opaque refresh token (30 дней). Refresh-токен
  хранится **только** SHA-256-хешем в `UserSessions`, при обновлении выполняется ротация сессии.
  Пароли — PBKDF2-HMAC-SHA256 (210 000 итераций, ASP.NET Core Identity `PasswordHasher`),
  в БД только хеш.
* **Авторизация.** Policy-based: `RequireUser`, `RequireModerator`, `RequireAdministrator`.
  Entitlements (`CREATE_GAME`, `CREATE_RECURRING_GAME`, `ADVANCED_SEARCH`, `ADVANCED_STATISTICS`)
  проверяются в handler'ах, никогда — в UI.
* **Не доверяем клиенту.** `OrganizerId`, `Price`, `Status`, `occupiedPlaces`, `Role`,
  `SubscriptionStatus` и любые расчётные поля всегда вычисляются на сервере.
* **Защита:** rate limiting (`auth`-политика 20/мин на IP, `api` — 300/мин), валидация DTO,
  ограничение размера и типа загружаемых изображений (≤5 МБ, jpeg/png/webp), CORS по списку доменов,
  единый формат ошибок без внутренних деталей, логи без паролей/токенов/PII.
* **Аудит.** Все действия модерации и администрирования пишутся в `AuditLogs` (актор, роль, действие,
  сущность, IP, время).
* **Приватность.** Удаление аккаунта — анонимизация (сохранение минимально необходимых записей
  для истории игр и юридических требований), предусмотрен экспорт профиля.

## 5. Данные

* Единственная СУБД — **PostgreSQL 16** (локально — 14). SQLite отсутствует в зависимостях и
  конфигурации; это проверяется автотестом `ArchitectureTests`.
* Все PK — UUID (`gen_random_uuid()`), время — `timestamptz` в UTC + отдельный IANA `TimeZoneId`,
  деньги — `numeric(12,2)` + `Currency` (ISO 4217), JSON-поля — `jsonb`, enum'ы — строки.
* Миграции EF Core лежат в репозитории (`src/GroupGame.Infrastructure/Migrations`).
* Полное описание таблиц — `docs/DATABASE.md`, ER-диаграмма — `docs/ER_DIAGRAM.md`.

## 6. API

* REST/JSON под префиксом `/api`, ресурсно-ориентированные маршруты (`/api/games/{id}/join`).
* Единый конверт пагинации `{items,page,pageSize,totalCount,totalPages}`.
* Ошибки — RFC 7807 ProblemDetails, `title` = стабильный код ошибки.
* Документация: OpenAPI `/openapi/v1.json`, интерактивно — `/scalar`; контракт фиксируется в
  `docs/openapi.json` и из него генерируются TypeScript-типы для клиентов.
* Полный каталог эндпоинтов — `docs/API.md`.

## 7. Фоновые задачи

Выбран **Quartz.NET** (обоснование — `docs/adr/0001-background-jobs-quartz.md`):

| Задача | Расписание | Идемпотентность |
|---|---|---|
| Генерация экземпляров шаблонов | каждый час | unique `(TemplateId, StartDateTimeUtc)` |
| Напоминания за 24 / 12 / 3 ч (по настройке `notifications.reminder_hours`) | каждые 10 минут | тип уведомления + `DataJson.gameId`, не более одного на игру |
| Переходы статусов игр (`Open→InProgress→Completed`) | каждую минуту | условие по текущему статусу |
| Открытие окна рейтингов | каждый час | `RatingsOpenAt IS NULL` |
| Доставка push с ретраями | каждые 30 секунд | `PushAttempts`, `PushNextAttemptAt` |

## 8. Нефункциональные требования и эксплуатация

* Часовые пояса: хранение в UTC, расчёт локального времени на сервере (`startLocal` в DTO) и
  DST-safe конвертация при генерации повторяющихся игр.
* Идемпотентность: запись на игру, генерация экземпляров, платёжные callback.
* Health checks: `/health` (liveness), `/health/ready` (PostgreSQL).
* Логи: Serilog, структурированные, с `TraceId`; без секретов и PII.
* Конфигурация: три режима запуска — `Development`, `Test`, `Production`
  (`scripts/run-api.ps1 -Mode`). Development/Test используют `GroupeGameBaseTest` и демо-оплату,
  Production — только `GroupeGameBase`, без демо-данных; оплата — через внешний реальный провайдер
  (конкретный сервис пока не выбран → временный `Payments:Provider=Disabled` и ручная активация
  администратором; `Simulated` в Production запрещён на старте; ADR-0004). Секреты только через
  переменные окружения (`.env.example` без значений; `.local/proxy.env` не коммитится).
* Резервное копирование PostgreSQL: `pg_dump`/WAL-архив, регулярная проверка восстановления.
* CI (`.github/workflows/ci.yml`): restore → build → unit-тесты → запуск PostgreSQL-сервиса →
  integration-тесты → сборка frontend → `dotnet ef migrations has-pending-model-changes`.

## 9. Соответствие этапам ТЗ §24

| Этап | Содержание | Статус в репозитории |
|---|---|---|
| 1 | проектирование, ER, OpenAPI, каркас, авторизация, справочники | реализовано |
| 2 | MVP: профиль, каталог, создание игры, Main/Waitlist, транзакционная очередь, отмены, уведомления, мои игры, базовая админка | реализовано |
| 3 | шаблоны, посещаемость, рейтинги, blacklist, жалобы, подписки/entitlements, статистика, платежи | реализовано; внешний провайдер платежей пока не выбран (Production: временный `Disabled` + ручная активация), демо — симулятор Development/Test |

## 10. Известные ограничения и следующий шаг

* Внешний реальный платёжный провайдер пока не выбран. Production спроектирован под реальный
  сервис (web/Google Play/Apple); до его подключения включён временный `Payments:Provider=Disabled`:
  checkout → `503 PAYMENT_UNAVAILABLE`, подписку активирует администратор вручную (ADR-0004) —
  это временная схема, а не политика «оплата в Production отключена». Платёжный слой — заменяемый
  `IPaymentGateway` (`GroupGame.Application/Features/Payments`): `SimulatedPaymentGateway` работает
  только в Development/Test (демо-флоу: checkout → `Pending` → `simulate-payment` → `PendingApproval`
  → admin `confirm-payment` → `Active`; до подтверждения права не действуют), `DisabledPaymentGateway`
  — временная заглушка Production. `HandleBillingWebhookCommand` принимает подписанные callback-и
  реальных провайдеров; подключение сервиса — новая реализация интерфейса + регистрация в
  `PaymentsModule`, без изменения обработчиков подписок.
* Подписками можно управлять вручную из админ-панели (`/api/admin/subscriptions/*`, только
  `Administrator`): активация без оплаты (`provider: Manual`), приостановка (`Suspended`),
  возобновление, удаление; каждое действие пишется в `AuditLog`.
* Push в локальном окружении работает в режиме no-op при отсутствии `Push__ExpoAccessToken`;
  in-app уведомления полностью функциональны.
* Масштабирование фоновых задач на несколько инстансов потребует перехода Quartz на `AdoJobStore`
  (PostgreSQL) — код задач не меняется.
