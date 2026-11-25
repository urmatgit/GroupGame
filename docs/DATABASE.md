# База данных Group Game (PostgreSQL 14)

Документ описывает физическую модель данных, создаваемую миграцией `InitialCreate`
(`src/GroupGame.Infrastructure/Migrations`). Источник истины — EF Core-конфигурации в
`src/GroupGame.Infrastructure/Persistence/Configurations/`; документ сгенерирован из реальной схемы
`groupgame_dev` и не расходится с применённой миграцией.

## 1. Почему PostgreSQL 14 + EF Core 10

| Причина | Детали |
|---|---|
| Требование ТЗ | ТЗ v3.0 §19/§22: PostgreSQL, никакого SQLite (проверяется `ArchitectureTests`). |
| Транзакционная конкурентность | Join/Leave/promotion выполняются в транзакциях под PostgreSQL advisory lock; уникальные индексы — последний рубеж защиты от гонок. |
| UUID + `gen_random_uuid()` | Идентификаторы генерируются на сервере БД (расширение `pgcrypto`), клиент не может подделать PK. |
| `timestamptz` | Все моменты времени — UTC (`DateTimeOffset`), исходный часовой пояс хранится отдельно (`TimeZoneId`, IANA), поэтому переход на летнее/зимнее время обрабатывается корректно. |
| `numeric(12,2)` | Деньги без ошибок двоичной плавающей точки; валюта — ISO-4217 в отдельной колонке `Currency`. |
| `jsonb` | Гибкие payload-ы (`Notifications.DataJson`, `AuditLogs.DetailsJson`, `GameHistory.OldValuesJson/NewValuesJson`) с индексацией и валидацией JSON на уровне БД. |
| Enum строками | `varchar(32)` вместо int: значения читаемы в SQL/журналах и совпадают с JSON-контрактом API (camelCase). |
| Миграции в репозитории | Схема разворачивается с нуля (`dotnet ef database update`), CI проверяет миграции. |

## 2. Соглашения модели

* **PK** — `Id uuid PRIMARY KEY DEFAULT gen_random_uuid()` во всех 31 таблицах.
* **Аудит** — у «Auditable»-сущностей есть `CreatedAt`/`UpdatedAt timestamptz`; значения выставляет `GroupGameDbContext.SaveChanges` (UTC).
* **Enum** — `varchar(32)`, C#-enum конвертируется строкой (`HasConversion<string>()`), значение `==` имени члена enum.
* **Деньги** — `PriceAmount numeric(12,2) NOT NULL` + `Currency varchar(3) NOT NULL`.
* **JSON** — только для гибких payload-ов; бизнес-поля вынесены в обычные колонки.
* **FK-политика** — по умолчанию `ON DELETE RESTRICT`; `CASCADE` только для дочерних таблиц, которые не имеют самостоятельной ценности (участие, посещаемость, история игры, отзыв к оценке, состав плана, счётчики подписки).
* **Именование** — таблицы/колонки в PascalCase (как C#-свойства), индексы `IX_*` (обычные) и `UX_*` (уникальные), CHECK-и `CK_*`.

## 3. Таблицы по модулям

### 3.1 Идентичность и доступ

#### `Users` — Учётные записи пользователей (включая soft-delete).

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `Email` | varchar(320) | NOT NULL |
| `NormalizedEmail` | varchar(320) | NOT NULL |
| `PasswordHash` | varchar(512) | NOT NULL |
| `FirstName` | varchar(100) | NOT NULL |
| `LastName` | varchar(100) | NOT NULL |
| `PhotoUrl` | varchar(512) |  |
| `PhoneNumber` | varchar(32) |  |
| `CityId` | uuid | FK → `Cities.Id` |
| `PreferredLanguage` | varchar(8) | NOT NULL; DEFAULT 'ru'::character varying |
| `Status` | varchar(32) | NOT NULL |
| `EmailConfirmedAt` | timestamptz |  |
| `LastLoginAt` | timestamptz |  |
| `DeletedAt` | timestamptz |  |
| `CreatedAt` | timestamptz | NOT NULL |
| `UpdatedAt` | timestamptz | NOT NULL |

**Связи:** `CityId` → `Cities.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_Users_CityId` — INDEX (CityId)
- `IX_Users_Email` — INDEX (Email)
- `IX_Users_Status` — INDEX (Status)
- `IX_Users_Status_LastLoginAt` — INDEX (Status, LastLoginAt)
- `PK_Users` — UNIQUE INDEX (Id)
- `UX_Users_NormalizedEmail` — UNIQUE INDEX (NormalizedEmail)

**Удаление/архивация:** Soft delete: `DeletedAt`, `Status = Deleted`, e-mail заменяется placeholder-ом; физическое удаление блокируется FK RESTRICT ради аудита и истории.

#### `Roles` — Роли доступа (User/Moderator/Administrator).

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `Name` | varchar(64) | NOT NULL |
| `Description` | varchar(256) |  |

**Индексы:**
- `PK_Roles` — UNIQUE INDEX (Id)
- `UX_Roles_Name` — UNIQUE INDEX (Name)

**Удаление/архивация:** RESTRICT при наличии UserRoles; роли-справочник.

#### `UserRoles` — Связь пользователь–роль.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `UserId` | uuid | NOT NULL; FK → `Users.Id` |
| `RoleId` | uuid | NOT NULL; FK → `Roles.Id` |

**Связи:** `RoleId` → `Roles.Id` (ON DELETE RESTRICT); `UserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_UserRoles_RoleId` — INDEX (RoleId)
- `PK_UserRoles` — UNIQUE INDEX (Id)
- `UX_UserRoles_UserId_RoleId` — UNIQUE INDEX (UserId, RoleId)

**Удаление/архивация:** RESTRICT; при удалении пользователя (soft-delete) роли сохраняются для аудита, снимаются явно.

#### `UserSessions` — Сессии устройств и хэши refresh-токенов (ротация/отзыв).

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `UserId` | uuid | NOT NULL; FK → `Users.Id` |
| `RefreshTokenHash` | varchar(128) | NOT NULL |
| `RefreshTokenExpiresAt` | timestamptz | NOT NULL |
| `CreatedAt` | timestamptz | NOT NULL |
| `LastUsedAt` | timestamptz | NOT NULL |
| `RevokedAt` | timestamptz |  |
| `RevocationReason` | varchar(256) |  |
| `ReplacedBySessionId` | uuid | FK → `UserSessions.Id` |
| `DeviceName` | varchar(256) |  |
| `IpAddress` | varchar(64) |  |
| `UserAgent` | varchar(512) |  |

**Связи:** `ReplacedBySessionId` → `UserSessions.Id` (ON DELETE RESTRICT); `UserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_UserSessions_ReplacedBySessionId` — INDEX (ReplacedBySessionId)
- `IX_UserSessions_UserId` — INDEX (UserId)
- `IX_UserSessions_UserId_RevokedAt` — INDEX (UserId, RevokedAt)
- `PK_UserSessions` — UNIQUE INDEX (Id)
- `UX_UserSessions_RefreshTokenHash` — UNIQUE INDEX (RefreshTokenHash)
- `UX_UserSessions_UserId_RefreshTokenHash` — UNIQUE INDEX (UserId, RefreshTokenHash)

**Удаление/архивация:** RESTRICT на Users; чистка отозванных/истёкших сессий — фоновым job.

#### `UserTokens` — Одноразовые хэши токенов подтверждения e-mail и сброса пароля.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `UserId` | uuid | NOT NULL; FK → `Users.Id` |
| `Purpose` | varchar(32) | NOT NULL |
| `TokenHash` | varchar(128) | NOT NULL |
| `ExpiresAt` | timestamptz | NOT NULL |
| `UsedAt` | timestamptz |  |
| `CreatedAt` | timestamptz | NOT NULL |

**Связи:** `UserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_UserTokens_ExpiresAt` — INDEX (ExpiresAt)
- `IX_UserTokens_UserId_Purpose` — INDEX (UserId, Purpose)
- `PK_UserTokens` — UNIQUE INDEX (Id)
- `UX_UserTokens_TokenHash` — UNIQUE INDEX (TokenHash)

**Удаление/архивация:** RESTRICT на Users; удаление использованных/истёкших токенов job-ом.

### 3.2 Справочники

#### `Cities` — Справочник городов.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `Name` | varchar(128) | NOT NULL |
| `Region` | varchar(128) |  |
| `Latitude` | double precision |  |
| `Longitude` | double precision |  |
| `IsActive` | bool | NOT NULL |
| `CreatedAt` | timestamptz | NOT NULL |
| `UpdatedAt` | timestamptz | NOT NULL |

**Индексы:**
- `IX_Cities_IsActive` — INDEX (IsActive)
- `IX_Cities_Name` — INDEX (Name)
- `PK_Cities` — UNIQUE INDEX (Id)

**Удаление/архивация:** Не удаляется при наличии Venues/Games/Users — архивирование `IsActive = false`.

#### `Sports` — Виды спорта.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `Code` | varchar(64) | NOT NULL |
| `Name` | varchar(128) | NOT NULL |
| `Description` | varchar(1000) |  |
| `IconName` | varchar(64) |  |
| `IsActive` | bool | NOT NULL |
| `SortOrder` | int | NOT NULL |
| `CreatedAt` | timestamptz | NOT NULL |
| `UpdatedAt` | timestamptz | NOT NULL |

**Индексы:**
- `IX_Sports_IsActive_SortOrder` — INDEX (IsActive, SortOrder)
- `PK_Sports` — UNIQUE INDEX (Id)
- `UX_Sports_Code` — UNIQUE INDEX (Code)

**Удаление/архивация:** Не удаляется при наличии связанных данных; архивирование `IsActive = false`.

#### `SportLevels` — Уровни мастерства внутри вида спорта.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `SportId` | uuid | NOT NULL; FK → `Sports.Id` |
| `Name` | varchar(128) | NOT NULL |
| `Description` | varchar(1000) |  |
| `SortOrder` | int | NOT NULL |
| `IsActive` | bool | NOT NULL |
| `CreatedAt` | timestamptz | NOT NULL |
| `UpdatedAt` | timestamptz | NOT NULL |

**Связи:** `SportId` → `Sports.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_SportLevels_IsActive` — INDEX (IsActive)
- `IX_SportLevels_SportId_SortOrder` — INDEX (SportId, SortOrder)
- `PK_SportLevels` — UNIQUE INDEX (Id)

**Удаление/архивация:** Не удаляется при наличии UserSports/Games/GameTemplates; `IsActive = false`.

#### `Venues` — Площадки в городах.

> OwnerUserId (uuid, NULL) — владелец личного зала организатора; NULL — площадка платформы.
> Личные залы видны только владельцу и администраторам. Индекс IX_Venues_OwnerUserId, FK Venues.OwnerUserId → Users.Id (Restrict).

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `CityId` | uuid | NOT NULL; FK → `Cities.Id` |
| `Name` | varchar(200) | NOT NULL |
| `Address` | varchar(300) | NOT NULL |
| `Latitude` | double precision |  |
| `Longitude` | double precision |  |
| `Description` | varchar(1000) |  |
| `ContactInfo` | varchar(300) |  |
| `IsActive` | bool | NOT NULL |
| `CreatedAt` | timestamptz | NOT NULL |
| `UpdatedAt` | timestamptz | NOT NULL |

**Связи:** `CityId` → `Cities.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_Venues_CityId` — INDEX (CityId)
- `IX_Venues_CityId_IsActive` — INDEX (CityId, IsActive)
- `IX_Venues_Name` — INDEX (Name)
- `PK_Venues` — UNIQUE INDEX (Id)

**Удаление/архивация:** Не удаляется при наличии Games/GameTemplates; архивирование `IsActive = false`.

#### `UserSports` — Виды спорта и уровень пользователя.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `UserId` | uuid | NOT NULL; FK → `Users.Id` |
| `SportId` | uuid | NOT NULL; FK → `Sports.Id` |
| `LevelId` | uuid | FK → `SportLevels.Id` |
| `CreatedAt` | timestamptz | NOT NULL |

**Связи:** `LevelId` → `SportLevels.Id` (ON DELETE RESTRICT); `SportId` → `Sports.Id` (ON DELETE RESTRICT); `UserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_UserSports_LevelId` — INDEX (LevelId)
- `IX_UserSports_SportId` — INDEX (SportId)
- `PK_UserSports` — UNIQUE INDEX (Id)
- `UX_UserSports_UserId_SportId` — UNIQUE INDEX (UserId, SportId)

**Удаление/архивация:** RESTRICT; удаление при удалении профиля вида спорта пользователем.

### 3.3 Игры, участие и посещаемость

#### `GameTemplates` — Шаблоны повторяющихся игр (рекуррентность, горизонт генерации).

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `OrganizerId` | uuid | NOT NULL; FK → `Users.Id` |
| `SportId` | uuid | NOT NULL; FK → `Sports.Id` |
| `VenueId` | uuid | FK → `Venues.Id` |
| `LevelId` | uuid | FK → `SportLevels.Id` |
| `CityId` | uuid | FK → `Cities.Id` |
| `Name` | varchar(200) | NOT NULL |
| `Description` | varchar(2000) |  |
| `Rules` | varchar(2000) |  |
| `CustomAddress` | varchar(300) |  |
| `DurationMinutes` | int | NOT NULL |
| `StartTimeLocal` | time | NOT NULL |
| `Recurrence` | varchar(32) | NOT NULL |
| `DaysOfWeek` | int | NOT NULL |
| `StartDate` | date | NOT NULL |
| `EndDate` | date |  |
| `OccurrencesCount` | int |  |
| `TimeZoneId` | varchar(64) | NOT NULL; DEFAULT 'Europe/Moscow'::character varying |
| `MaxPlayers` | int | NOT NULL |
| `PriceAmount` | numeric(12,2) | NOT NULL |
| `Currency` | varchar(3) | NOT NULL |
| `CancellationDeadlineHours` | int | NOT NULL |
| `Visibility` | varchar(32) | NOT NULL |
| `Status` | varchar(32) | NOT NULL |
| `GeneratedUntil` | date |  |
| `PausedAt` | timestamptz |  |
| `CreatedAt` | timestamptz | NOT NULL |
| `UpdatedAt` | timestamptz | NOT NULL |

**Связи:** `CityId` → `Cities.Id` (ON DELETE RESTRICT); `LevelId` → `SportLevels.Id` (ON DELETE RESTRICT); `SportId` → `Sports.Id` (ON DELETE RESTRICT); `OrganizerId` → `Users.Id` (ON DELETE RESTRICT); `VenueId` → `Venues.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_GameTemplates_CityId` — INDEX (CityId)
- `IX_GameTemplates_LevelId` — INDEX (LevelId)
- `IX_GameTemplates_OrganizerId` — INDEX (OrganizerId)
- `IX_GameTemplates_SportId` — INDEX (SportId)
- `IX_GameTemplates_Status_StartDate` — INDEX (Status, StartDate)
- `IX_GameTemplates_VenueId` — INDEX (VenueId)
- `PK_GameTemplates` — UNIQUE INDEX (Id)

**CHECK-ограничения:** `CK_GameTemplates_DurationMinutes_Positive`: `CHECK (("DurationMinutes" > 0))`; `CK_GameTemplates_MaxPlayers_Positive`: `CHECK (("MaxPlayers" > 0))`; `CK_GameTemplates_PriceAmount_NonNegative`: `CHECK (("PriceAmount" >= (0)::numeric))`.

**Удаление/архивация:** Не удаляется при наличии Games (RESTRICT); архивирование `Status = Archived`.

#### `Games` — Игры: расписание, место, цена, статус набора, окно оценок.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `OrganizerId` | uuid | NOT NULL; FK → `Users.Id` |
| `SportId` | uuid | NOT NULL; FK → `Sports.Id` |
| `VenueId` | uuid | FK → `Venues.Id` |
| `LevelId` | uuid | FK → `SportLevels.Id` |
| `CityId` | uuid | FK → `Cities.Id` |
| `Name` | varchar(200) | NOT NULL |
| `CustomAddress` | varchar(300) |  |
| `StartDateTimeUtc` | timestamptz | NOT NULL |
| `EndDateTimeUtc` | timestamptz | NOT NULL |
| `TimeZoneId` | varchar(64) | NOT NULL; DEFAULT 'UTC'::character varying |
| `MaxPlayers` | int | NOT NULL |
| `PriceAmount` | numeric(12,2) | NOT NULL |
| `Currency` | varchar(3) | NOT NULL |
| `Description` | varchar(2000) |  |
| `Rules` | varchar(2000) |  |
| `Visibility` | varchar(32) | NOT NULL |
| `CancellationDeadlineHours` | int | NOT NULL |
| `Status` | varchar(32) | NOT NULL |
| `CancelledAt` | timestamptz |  |
| `CancelReason` | varchar(500) |  |
| `CancelledByUserId` | uuid | FK → `Users.Id` |
| `CompletedAt` | timestamptz |  |
| `RatingsOpenAt` | timestamptz |  |
| `TemplateId` | uuid | FK → `GameTemplates.Id` |
| `CreatedAt` | timestamptz | NOT NULL |
| `UpdatedAt` | timestamptz | NOT NULL |

**Связи:** `CityId` → `Cities.Id` (ON DELETE RESTRICT); `TemplateId` → `GameTemplates.Id` (ON DELETE RESTRICT); `LevelId` → `SportLevels.Id` (ON DELETE RESTRICT); `SportId` → `Sports.Id` (ON DELETE RESTRICT); `CancelledByUserId` → `Users.Id` (ON DELETE RESTRICT); `OrganizerId` → `Users.Id` (ON DELETE RESTRICT); `VenueId` → `Venues.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_Games_CancelledByUserId` — INDEX (CancelledByUserId)
- `IX_Games_CityId` — INDEX (CityId)
- `IX_Games_CityId_SportId_StartDateTimeUtc` — INDEX (CityId, SportId, StartDateTimeUtc)
- `IX_Games_LevelId` — INDEX (LevelId)
- `IX_Games_OrganizerId` — INDEX (OrganizerId)
- `IX_Games_SportId` — INDEX (SportId)
- `IX_Games_StartDateTimeUtc` — INDEX (StartDateTimeUtc)
- `IX_Games_StartDateTimeUtc_Status` — INDEX (StartDateTimeUtc, Status)
- `IX_Games_Status` — INDEX (Status)
- `IX_Games_TemplateId` — INDEX (TemplateId)
- `IX_Games_VenueId` — INDEX (VenueId)
- `PK_Games` — UNIQUE INDEX (Id)
- `UX_Games_TemplateId_StartDateTimeUtc` — UNIQUE INDEX (TemplateId, StartDateTimeUtc) WHERE TemplateId IS NOT NULL

**CHECK-ограничения:** `CK_Games_MaxPlayers_Positive`: `CHECK (("MaxPlayers" > 0))`; `CK_Games_Period`: `CHECK (("EndDateTimeUtc" > "StartDateTimeUtc"))`; `CK_Games_PriceAmount_NonNegative`: `CHECK (("PriceAmount" >= (0)::numeric))`.

**Удаление/архивация:** Бизнес-правило: не удалять, а отменять (`Status = Cancelled`) или завершать. Удаление каскадно чистит дочерние таблицы участия/посещаемости/истории.

#### `GameParticipants` — Текущее участие в игре: Main-состав и FIFO-резерв.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `GameId` | uuid | NOT NULL; FK → `Games.Id` |
| `UserId` | uuid | NOT NULL; FK → `Users.Id` |
| `Status` | varchar(32) | NOT NULL |
| `QueuePosition` | int |  |
| `JoinedAt` | timestamptz | NOT NULL |
| `LeftAt` | timestamptz |  |
| `CancellationReason` | varchar(500) |  |
| `CancelledByUserId` | uuid | FK → `Users.Id` |
| `IsLateCancellation` | bool | NOT NULL |
| `CreatedAt` | timestamptz | NOT NULL |
| `UpdatedAt` | timestamptz | NOT NULL |

**Связи:** `GameId` → `Games.Id` (ON DELETE CASCADE); `CancelledByUserId` → `Users.Id` (ON DELETE RESTRICT); `UserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_GameParticipants_CancelledByUserId` — INDEX (CancelledByUserId)
- `IX_GameParticipants_GameId_Status_QueuePosition` — INDEX (GameId, Status, QueuePosition)
- `IX_GameParticipants_UserId` — INDEX (UserId)
- `IX_GameParticipants_UserId_Status` — INDEX (UserId, Status)
- `PK_GameParticipants` — UNIQUE INDEX (Id)
- `UX_GameParticipants_GameId_UserId` — UNIQUE INDEX (GameId, UserId)

**CHECK-ограничения:** `CK_GameParticipants_QueuePosition_Positive`: `CHECK ((("QueuePosition" IS NULL) OR ("QueuePosition" >= 1)))`.

**Удаление/архивация:** CASCADE при удалении игры; бизнес-путь — статус Cancelled/Removed, физического удаления нет.

#### `GameParticipantHistory` — История статусов участия (Main/Waitlist/Cancelled).

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `GameId` | uuid | NOT NULL; FK → `Games.Id` |
| `UserId` | uuid | NOT NULL; FK → `Users.Id` |
| `FromStatus` | varchar(32) |  |
| `ToStatus` | varchar(32) | NOT NULL |
| `QueuePosition` | int |  |
| `ChangedByUserId` | uuid | FK → `Users.Id` |
| `Reason` | varchar(500) |  |
| `CreatedAt` | timestamptz | NOT NULL |

**Связи:** `GameId` → `Games.Id` (ON DELETE CASCADE); `ChangedByUserId` → `Users.Id` (ON DELETE RESTRICT); `UserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_GameParticipantHistory_ChangedByUserId` — INDEX (ChangedByUserId)
- `IX_GameParticipantHistory_GameId_CreatedAt` — INDEX (GameId, CreatedAt)
- `IX_GameParticipantHistory_UserId` — INDEX (UserId)
- `PK_GameParticipantHistory` — UNIQUE INDEX (Id)

**Удаление/архивация:** CASCADE при удалении игры; append-only.

#### `GameAttendance` — Посещаемость: Attended/NoShow/Excused, проставляется организатором.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `GameId` | uuid | NOT NULL; FK → `Games.Id` |
| `UserId` | uuid | NOT NULL; FK → `Users.Id` |
| `MarkedByUserId` | uuid | NOT NULL; FK → `Users.Id` |
| `Status` | varchar(32) | NOT NULL |
| `Comment` | varchar(500) |  |
| `MarkedAt` | timestamptz | NOT NULL |

**Связи:** `GameId` → `Games.Id` (ON DELETE CASCADE); `MarkedByUserId` → `Users.Id` (ON DELETE RESTRICT); `UserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_GameAttendance_MarkedByUserId` — INDEX (MarkedByUserId)
- `IX_GameAttendance_UserId` — INDEX (UserId)
- `PK_GameAttendance` — UNIQUE INDEX (Id)
- `UX_GameAttendance_GameId_UserId` — UNIQUE INDEX (GameId, UserId)

**Удаление/архивация:** CASCADE при удалении игры; иначе обновляется in place (UNIQUE GameId+UserId).

#### `GameHistory` — История изменений игры (append-only).

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `GameId` | uuid | NOT NULL; FK → `Games.Id` |
| `ChangeType` | varchar(32) | NOT NULL |
| `Description` | varchar(1000) | NOT NULL |
| `ChangedByUserId` | uuid | FK → `Users.Id` |
| `OldValuesJson` | jsonb |  |
| `NewValuesJson` | jsonb |  |
| `CreatedAt` | timestamptz | NOT NULL |

**Связи:** `GameId` → `Games.Id` (ON DELETE CASCADE); `ChangedByUserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_GameHistory_ChangedByUserId` — INDEX (ChangedByUserId)
- `IX_GameHistory_GameId_CreatedAt` — INDEX (GameId, CreatedAt)
- `PK_GameHistory` — UNIQUE INDEX (Id)

**Удаление/архивация:** CASCADE при удалении игры; append-only, `OldValuesJson`/`NewValuesJson`.

### 3.4 Рейтинги, модерация и аудит

#### `Ratings` — Оценки 1–5 между участниками игры (окно скрытия).

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `GameId` | uuid | NOT NULL; FK → `Games.Id` |
| `FromUserId` | uuid | NOT NULL; FK → `Users.Id` |
| `ToUserId` | uuid | NOT NULL; FK → `Users.Id` |
| `Score` | int | NOT NULL |
| `IsVisible` | bool | NOT NULL |
| `VisibleAt` | timestamptz |  |
| `CreatedAt` | timestamptz | NOT NULL |

**Связи:** `GameId` → `Games.Id` (ON DELETE RESTRICT); `FromUserId` → `Users.Id` (ON DELETE RESTRICT); `ToUserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_Ratings_FromUserId` — INDEX (FromUserId)
- `IX_Ratings_ToUserId` — INDEX (ToUserId)
- `IX_Ratings_ToUserId_IsVisible_CreatedAt` — INDEX (ToUserId, IsVisible, CreatedAt)
- `PK_Ratings` — UNIQUE INDEX (Id)
- `UX_Ratings_GameId_FromUserId_ToUserId` — UNIQUE INDEX (GameId, FromUserId, ToUserId)

**CHECK-ограничения:** `CK_Ratings_Score_Range`: `CHECK ((("Score" >= 1) AND ("Score" <= 5)))`.

**Удаление/архивация:** RESTRICT на Games/Users: оценки — часть репутационной истории; скрываются `IsVisible`.

#### `Reviews` — Текстовый отзыв к оценке (1:1) с модерацией.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `RatingId` | uuid | NOT NULL; FK → `Ratings.Id` |
| `Text` | varchar(2000) | NOT NULL |
| `IsHidden` | bool | NOT NULL |
| `ModeratedByUserId` | uuid | FK → `Users.Id` |
| `ModerationNote` | varchar(1000) |  |
| `CreatedAt` | timestamptz | NOT NULL |

**Связи:** `RatingId` → `Ratings.Id` (ON DELETE CASCADE); `ModeratedByUserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_Reviews_IsHidden_CreatedAt` — INDEX (IsHidden, CreatedAt)
- `IX_Reviews_ModeratedByUserId` — INDEX (ModeratedByUserId)
- `IX_Reviews_RatingId` — UNIQUE INDEX (RatingId)
- `PK_Reviews` — UNIQUE INDEX (Id)

**Удаление/архивация:** CASCADE при удалении оценки; модерация через `IsHidden`.

#### `BlacklistEntries` — Личный чёрный список организатора (запрет записи на его игры).

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `OwnerUserId` | uuid | NOT NULL; FK → `Users.Id` |
| `BlockedUserId` | uuid | NOT NULL; FK → `Users.Id` |
| `Reason` | varchar(500) |  |
| `CreatedAt` | timestamptz | NOT NULL |

**Связи:** `BlockedUserId` → `Users.Id` (ON DELETE RESTRICT); `OwnerUserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_BlacklistEntries_BlockedUserId` — INDEX (BlockedUserId)
- `IX_BlacklistEntries_CreatedAt` — INDEX (CreatedAt)
- `PK_BlacklistEntries` — UNIQUE INDEX (Id)
- `UX_BlacklistEntries_OwnerUserId_BlockedUserId` — UNIQUE INDEX (OwnerUserId, BlockedUserId)

**CHECK-ограничения:** `CK_BlacklistEntries_DifferentUsers`: `CHECK (("OwnerUserId" <> "BlockedUserId"))`.

**Удаление/архивация:** Удаляется при снятии блокировки (DELETE); FK на Users — RESTRICT.

#### `Complaints` — Жалобы пользователей на пользователя или игру и их разбор.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `ReporterUserId` | uuid | NOT NULL; FK → `Users.Id` |
| `TargetType` | varchar(32) | NOT NULL |
| `TargetUserId` | uuid | FK → `Users.Id` |
| `TargetGameId` | uuid | FK → `Games.Id` |
| `Category` | varchar(32) | NOT NULL |
| `Description` | varchar(4000) | NOT NULL |
| `Status` | varchar(32) | NOT NULL |
| `Resolution` | varchar(32) | NOT NULL |
| `ResolutionNote` | varchar(2000) |  |
| `ResolvedByUserId` | uuid | FK → `Users.Id` |
| `ResolvedAt` | timestamptz |  |
| `CreatedAt` | timestamptz | NOT NULL |
| `UpdatedAt` | timestamptz | NOT NULL |

**Связи:** `TargetGameId` → `Games.Id` (ON DELETE RESTRICT); `ReporterUserId` → `Users.Id` (ON DELETE RESTRICT); `ResolvedByUserId` → `Users.Id` (ON DELETE RESTRICT); `TargetUserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_Complaints_ReporterUserId` — INDEX (ReporterUserId)
- `IX_Complaints_ResolvedByUserId` — INDEX (ResolvedByUserId)
- `IX_Complaints_Status_CreatedAt` — INDEX (Status, CreatedAt)
- `IX_Complaints_TargetGameId` — INDEX (TargetGameId)
- `IX_Complaints_TargetUserId` — INDEX (TargetUserId)
- `PK_Complaints` — UNIQUE INDEX (Id)

**Удаление/архивация:** Не удаляется; жизненный цикл через Status (New → InReview → Resolved/Rejected).

#### `ModerationActions` — Применённые санкции модерации (история, не удаляется).

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `UserId` | uuid | NOT NULL; FK → `Users.Id` |
| `Type` | varchar(32) | NOT NULL |
| `Reason` | varchar(2000) | NOT NULL |
| `ComplaintId` | uuid | FK → `Complaints.Id` |
| `CreatedByUserId` | uuid | NOT NULL; FK → `Users.Id` |
| `StartsAt` | timestamptz | NOT NULL |
| `EndsAt` | timestamptz |  |
| `IsActive` | bool | NOT NULL |
| `CreatedAt` | timestamptz | NOT NULL |

**Связи:** `ComplaintId` → `Complaints.Id` (ON DELETE RESTRICT); `CreatedByUserId` → `Users.Id` (ON DELETE RESTRICT); `UserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_ModerationActions_ComplaintId` — INDEX (ComplaintId)
- `IX_ModerationActions_CreatedAt` — INDEX (CreatedAt)
- `IX_ModerationActions_CreatedByUserId` — INDEX (CreatedByUserId)
- `IX_ModerationActions_UserId_IsActive` — INDEX (UserId, IsActive)
- `PK_ModerationActions` — UNIQUE INDEX (Id)

**Удаление/архивация:** История санкций; удаление запрещено (RESTRICT), деактивация `IsActive = false`/`EndsAt`.

#### `AuditLogs` — Неизменяемый журнал административных и модераторских действий.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `ActorUserId` | uuid | FK → `Users.Id` |
| `ActorRole` | varchar(64) | NOT NULL; DEFAULT 'System'::character varying |
| `Action` | varchar(128) | NOT NULL |
| `EntityType` | varchar(64) | NOT NULL |
| `EntityId` | uuid |  |
| `DetailsJson` | jsonb |  |
| `IpAddress` | varchar(64) |  |
| `CreatedAt` | timestamptz | NOT NULL |

**Связи:** `ActorUserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_AuditLogs_Action_CreatedAt` — INDEX (Action, CreatedAt)
- `IX_AuditLogs_ActorUserId` — INDEX (ActorUserId)
- `IX_AuditLogs_CreatedAt` — INDEX (CreatedAt)
- `IX_AuditLogs_EntityType_EntityId` — INDEX (EntityType, EntityId)
- `PK_AuditLogs` — UNIQUE INDEX (Id)

**Удаление/архивация:** Только append-only. Удаление запрещено; очистка старых записей — фоновым job по ретеншену (>= 1 года).

### 3.5 Подписки и права

#### `SubscriptionPlans` — Тарифные планы подписок.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `Code` | varchar(64) | NOT NULL |
| `Name` | varchar(128) | NOT NULL |
| `Description` | varchar(2000) |  |
| `PriceAmount` | numeric(12,2) | NOT NULL |
| `Currency` | varchar(3) | NOT NULL |
| `BillingPeriod` | varchar(32) | NOT NULL |
| `IsActive` | bool | NOT NULL |
| `SortOrder` | int | NOT NULL |
| `CreatedAt` | timestamptz | NOT NULL |
| `UpdatedAt` | timestamptz | NOT NULL |

**Индексы:**
- `IX_SubscriptionPlans_IsActive_SortOrder` — INDEX (IsActive, SortOrder)
- `PK_SubscriptionPlans` — UNIQUE INDEX (Id)
- `UX_SubscriptionPlans_Code` — UNIQUE INDEX (Code)

**CHECK-ограничения:** `CK_SubscriptionPlans_PriceAmount_NonNegative`: `CHECK (("PriceAmount" >= (0)::numeric))`.

**Удаление/архивация:** Не удаляется при наличии Subscriptions/PlanEntitlements; `IsActive = false`.

#### `Entitlements` — Каталог прав платформы (CREATE_GAME и т.п.).

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `Code` | varchar(64) | NOT NULL |
| `Name` | varchar(128) | NOT NULL |
| `Description` | varchar(1000) |  |

**Индексы:**
- `PK_Entitlements` — UNIQUE INDEX (Id)
- `UX_Entitlements_Code` — UNIQUE INDEX (Code)

**Удаление/архивация:** Справочник; удаление только если нет PlanEntitlements (RESTRICT).

#### `PlanEntitlements` — Состав тарифного плана: какие права и с какими лимитами.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `PlanId` | uuid | NOT NULL; FK → `SubscriptionPlans.Id` |
| `EntitlementId` | uuid | NOT NULL; FK → `Entitlements.Id` |
| `LimitValue` | int |  |
| `PeriodDays` | int |  |

**Связи:** `EntitlementId` → `Entitlements.Id` (ON DELETE RESTRICT); `PlanId` → `SubscriptionPlans.Id` (ON DELETE CASCADE).

**Индексы:**
- `IX_PlanEntitlements_EntitlementId` — INDEX (EntitlementId)
- `PK_PlanEntitlements` — UNIQUE INDEX (Id)
- `UX_PlanEntitlements_PlanId_EntitlementId` — UNIQUE INDEX (PlanId, EntitlementId)

**CHECK-ограничения:** `CK_PlanEntitlements_LimitValue_NonNegative`: `CHECK ((("LimitValue" IS NULL) OR ("LimitValue" >= 0)))`; `CK_PlanEntitlements_PeriodDays_Positive`: `CHECK ((("PeriodDays" IS NULL) OR ("PeriodDays" > 0)))`.

**Удаление/архивация:** CASCADE при удалении плана; иначе RESTRICT на Entitlement.

#### `Subscriptions` — Подписки пользователей и их периоды.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `UserId` | uuid | NOT NULL; FK → `Users.Id` |
| `PlanId` | uuid | NOT NULL; FK → `SubscriptionPlans.Id` |
| `Status` | varchar(32) | NOT NULL |
| `StartedAt` | timestamptz | NOT NULL |
| `CurrentPeriodStart` | timestamptz | NOT NULL |
| `CurrentPeriodEnd` | timestamptz | NOT NULL |
| `CancelledAt` | timestamptz |  |
| `AutoRenew` | bool | NOT NULL |
| `Provider` | varchar(32) | NOT NULL |
| `ExternalId` | varchar(256) |  |
| `CreatedAt` | timestamptz | NOT NULL |
| `UpdatedAt` | timestamptz | NOT NULL |

**Связи:** `PlanId` → `SubscriptionPlans.Id` (ON DELETE RESTRICT); `UserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_Subscriptions_ExternalId` — INDEX (ExternalId)
- `IX_Subscriptions_PlanId` — INDEX (PlanId)
- `IX_Subscriptions_Status_CurrentPeriodEnd` — INDEX (Status, CurrentPeriodEnd)
- `IX_Subscriptions_UserId` — INDEX (UserId)
- `IX_Subscriptions_UserId_Status` — INDEX (UserId, Status)
- `PK_Subscriptions` — UNIQUE INDEX (Id)

**Удаление/архивация:** Не удаляется: отмена/истечение через Status; история платежей и периодов сохраняется.

#### `SubscriptionUsage` — Счётчики использования прав за период подписки.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `SubscriptionId` | uuid | NOT NULL; FK → `Subscriptions.Id` |
| `EntitlementCode` | varchar(64) | NOT NULL |
| `PeriodStart` | timestamptz | NOT NULL |
| `UsedCount` | int | NOT NULL |

**Связи:** `SubscriptionId` → `Subscriptions.Id` (ON DELETE CASCADE).

**Индексы:**
- `IX_SubscriptionUsage_SubscriptionId` — INDEX (SubscriptionId)
- `PK_SubscriptionUsage` — UNIQUE INDEX (Id)
- `UX_SubscriptionUsage_SubscriptionId_EntitlementCode_PeriodStart` — UNIQUE INDEX (SubscriptionId, EntitlementCode, PeriodStart)

**CHECK-ограничения:** `CK_SubscriptionUsage_UsedCount_NonNegative`: `CHECK (("UsedCount" >= 0))`.

**Удаление/архивация:** CASCADE при удалении подписки; иначе счётчики обновляются in place.

### 3.6 Уведомления и платформа

#### `Notifications` — In-app уведомления и состояние push-доставки.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `UserId` | uuid | NOT NULL; FK → `Users.Id` |
| `Type` | varchar(32) | NOT NULL |
| `Title` | varchar(200) | NOT NULL |
| `Message` | varchar(2000) | NOT NULL |
| `IsRead` | bool | NOT NULL |
| `CreatedAt` | timestamptz | NOT NULL |
| `ReadAt` | timestamptz |  |
| `DataJson` | jsonb |  |
| `PushAttempts` | int | NOT NULL |
| `PushSentAt` | timestamptz |  |
| `PushNextAttemptAt` | timestamptz |  |
| `PushError` | varchar(1000) |  |

**Связи:** `UserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_Notifications_PushNextAttemptAt` — INDEX (PushNextAttemptAt)
- `IX_Notifications_UserId_CreatedAt` — INDEX (UserId, CreatedAt)
- `IX_Notifications_UserId_IsRead_CreatedAt` — INDEX (UserId, IsRead, CreatedAt)
- `IX_Notifications_UserId_Type` — INDEX (UserId, Type)
- `PK_Notifications` — UNIQUE INDEX (Id)

**CHECK-ограничения:** `CK_Notifications_PushAttempts_NonNegative`: `CHECK (("PushAttempts" >= 0))`.

**Удаление/архивация:** Ретеншен-очистка фоновым job (например, старше 90 дней); FK на Users — RESTRICT.

#### `NotificationPreferences` — Пользовательские переключатели уведомлений по типу и каналу.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `UserId` | uuid | NOT NULL; FK → `Users.Id` |
| `Type` | varchar(32) | NOT NULL |
| `Channel` | varchar(32) | NOT NULL |
| `IsEnabled` | bool | NOT NULL |
| `UpdatedAt` | timestamptz | NOT NULL |

**Связи:** `UserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `PK_NotificationPreferences` — UNIQUE INDEX (Id)
- `UX_NotificationPreferences_UserId_Type_Channel` — UNIQUE INDEX (UserId, Type, Channel)

**Удаление/архивация:** Удаление при сбросе настроек (RESTRICT на Users).

#### `SystemSettings` — Key/value-настройки платформы (редактируются в админке).

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `Key` | varchar(128) | NOT NULL |
| `Value` | text | NOT NULL |
| `ValueType` | varchar(32) | NOT NULL |
| `Description` | varchar(500) |  |
| `UpdatedAt` | timestamptz | NOT NULL |
| `UpdatedByUserId` | uuid | FK → `Users.Id` |

**Связи:** `UpdatedByUserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_SystemSettings_UpdatedByUserId` — INDEX (UpdatedByUserId)
- `PK_SystemSettings` — UNIQUE INDEX (Id)
- `UX_SystemSettings_Key` — UNIQUE INDEX (Key)

**Удаление/архивация:** Key/value; удаление ключа — только администратором, по умолчанию не удаляется.

#### `PushDevices` — Push-токены Expo по устройствам пользователя.

| Колонка | Тип | Примечание |
|---|---|---|
| `Id` | uuid | NOT NULL; PK; DEFAULT gen_random_uuid() |
| `UserId` | uuid | NOT NULL; FK → `Users.Id` |
| `ExpoPushToken` | varchar(512) | NOT NULL |
| `Platform` | varchar(32) |  |
| `RegisteredAt` | timestamptz | NOT NULL |
| `LastSeenAt` | timestamptz |  |
| `IsActive` | bool | NOT NULL |

**Связи:** `UserId` → `Users.Id` (ON DELETE RESTRICT).

**Индексы:**
- `IX_PushDevices_UserId_IsActive` — INDEX (UserId, IsActive)
- `PK_PushDevices` — UNIQUE INDEX (Id)
- `UX_PushDevices_ExpoPushToken` — UNIQUE INDEX (ExpoPushToken)

**Удаление/архивация:** Не удаляется жёстко — деактивация `IsActive = false`/`LastSeenAt`; токен уникален.

## 4. Критичные индексы и ограничения

| Ограничение | Таблица | Назначение |
|---|---|---|
| `UX_Users_NormalizedEmail` | Users | Один аккаунт на нормализованный e-mail; вход ищет по нему. |
| `UX_GameParticipants_GameId_UserId` | GameParticipants | Идемпотентность Join/Leave: одна строка участия на пару игра–пользователь. |
| `IX_GameParticipants_GameId_Status_QueuePosition` | GameParticipants | Выборка Main-состава и FIFO-резерва (`FOR UPDATE` по очереди). |
| `UX_GameAttendance_GameId_UserId` | GameAttendance | Идемпотентная отметка посещаемости. |
| `UX_Ratings_GameId_FromUserId_ToUserId` | Ratings | Запрет повторной оценки той же пары в игре. |
| `UX_Games_TemplateId_StartDateTimeUtc` (partial) | Games | Идемпотентная генерация экземпляров шаблона: `WHERE "TemplateId" IS NOT NULL`. |
| `IX_Games_CityId_SportId_StartDateTimeUtc` | Games | Лента/поиск предстоящих игр по городу и виду спорта. |
| `IX_Games_StartDateTimeUtc_Status` | Games | Планировщики (напоминания, завершение игр, окно оценок). |
| `UX_BlacklistEntries_OwnerUserId_BlockedUserId` | BlacklistEntries | Одна блокировка на пару, проверка при Join. |
| `UX_UserSports_UserId_SportId` | UserSports | Один вид спорта пользователя — одна запись. |
| `UX_UserSessions_RefreshTokenHash` | UserSessions | Поиск сессии по хэшу refresh-токена при ротации. |
| `UX_PlanEntitlements_PlanId_EntitlementId` | PlanEntitlements | Нет дублей прав в плане. |
| `UX_SubscriptionUsage_SubscriptionId_EntitlementCode_PeriodStart` | SubscriptionUsage | Счётчик использования права за период. |
| `UX_NotificationPreferences_UserId_Type_Channel` | NotificationPreferences | Один переключатель на пользователя/тип/канал. |
| `UX_Sports_Code`, `UX_Entitlements_Code`, `UX_SubscriptionPlans_Code` | справочники | Стабильные машинные коды для клиентов и проверок прав. |
| `UX_SystemSettings_Key` | SystemSettings | Уникальный ключ настройки. |
| `IX_Notifications_UserId_IsRead_CreatedAt` | Notifications | Центр уведомлений: последние/непрочитанные. |
| `IX_AuditLogs_CreatedAt` | AuditLogs | Журнал по времени, ретеншен и разбор инцидентов. |

## 5. Политика удаления и архивации

| Группа | Политика |
|---|---|
| Пользователи | Soft delete: `DeletedAt`, `Status = Deleted`, e-mail-заглушка; физическое удаление блокируется FK RESTRICT. |
| Справочники (Cities, Sports, SportLevels, Venues, SubscriptionPlans) | Не удаляются при наличии ссылок; архивирование флагом `IsActive = false`. |
| Игры | Не удаляются бизнес-правилом: `Status = Cancelled`/`Completed`. При техническом удалении каскадно чистятся дочерние таблицы участия/посещаемости/истории. |
| Участие и посещаемость | Статусные переходы (`Cancelled`, `Removed`, `Waitlist → Main`); история пишется в `GameParticipantHistory`/`GameHistory` (append-only). |
| Рейтинги/отзывы | Не удаляются: скрываются (`IsVisible = false`, `IsHidden = true`); отзыв удаляется каскадом только вместе с оценкой. |
| Аудит и модерация | Append-only: `AuditLogs`, `ModerationActions`, `GameHistory`, `GameParticipantHistory`; очистка — только ретеншен-job по сроку. |
| Подписки | История периодов и счётчиков сохраняется; отмена — `Status = Cancelled`, истечение — `Expired`. |
| Уведомления | Ретеншен-очистка прочитанных/старых уведомлений фоновым job (например, 90 дней). |
| Сессии и токены | Отзыв через `RevokedAt`; использованные/истёкшие записи удаляются job-ом. |
| Push-устройства | Деактивация `IsActive = false`; строка удаляется при явном unregister. |

## 6. Применение миграций и проверка

```powershell
# окружение (прокси/кэш/локальный PostgreSQL)
. .\scripts\_env.ps1

# применить схему к groupgame_dev
C:\Git\My\GroupGame\.local\tools\dotnet-ef.exe database update -p src/GroupGame.Infrastructure -s src/GroupGame.Api

# проверить список таблиц (ожидается 31 доменная + __EFMigrationsHistory)
& "C:\Program Files\PostgreSQL\14\bin\psql.exe" -h 127.0.0.1 -p 55432 -U postgres -d groupgame_dev -c "\dt"
```

Test-окружение (`groupgame_test`) пересоздаётся harness-ом интеграционных тестов:
`DROP SCHEMA public CASCADE; CREATE SCHEMA public;` и `Database.Migrate()` / `EnsureCreated` перед прогоном.

## 7. Известные ограничения

* `CREATE EXTENSION pgcrypto` выполняется миграцией; на управляемых PostgreSQL-инстансах может потребоваться роль с правом `CREATE EXTENSION`.
* Частичный уникальный индекс `Games(TemplateId, StartDateTimeUtc)` действует только для игр, созданных из шаблона (`TemplateId IS NOT NULL`); обычные игры ограничены бизнес-валидацией.
* Soft-delete пользователя не мешает FK RESTRICT: исторические записи (игры, оценки, аудит) сохраняют ссылку на удалённый аккаунт.
* Очистка по ретеншену (уведомления, сессии, токены, аудит) реализуется фоновыми job-ами; на уровне схемы автоматического TTL нет.
* Полнотекстовый/геопоиск в MVP не выделен в отдельные индексы: фильтрация по городу/спорту/времени покрыта btree-индексами; при росте каталога можно добавить `pg_trgm`/PostGIS без изменения контракта.

