# ER-диаграмма базы данных Group Game

Mermaid-диаграмма всех 31 таблиц и связей по внешним ключам. Полное описание колонок, индексов и
ограничений — в [DATABASE.md](DATABASE.md); исходник схемы — миграция `InitialCreate`.

Обозначения: `||` — ровно один, `|o` — ноль или один (nullable FK), `o{` — много; `PK`/`FK` — ключи.

```mermaid
erDiagram
    AuditLogs {
        uuid Id PK
        uuid ActorUserId FK
        varchar ActorRole
        varchar Action
        varchar EntityType
        uuid EntityId
        varchar DetailsJson
        varchar IpAddress
        timestamptz CreatedAt
    }
    BlacklistEntries {
        uuid Id PK
        uuid OwnerUserId FK
        uuid BlockedUserId FK
        varchar Reason
        timestamptz CreatedAt
    }
    Cities {
        uuid Id PK
        varchar Name
        varchar Region
        float Latitude
        float Longitude
        bool IsActive
        timestamptz CreatedAt
        timestamptz UpdatedAt
    }
    Complaints {
        uuid Id PK
        uuid ReporterUserId FK
        varchar TargetType
        uuid TargetUserId FK
        uuid TargetGameId FK
        varchar Category
        varchar Description
        varchar Status
        varchar Resolution
        varchar ResolutionNote
        uuid ResolvedByUserId FK
        timestamptz ResolvedAt
        timestamptz CreatedAt
        timestamptz UpdatedAt
    }
    Entitlements {
        uuid Id PK
        varchar Code
        varchar Name
        varchar Description
    }
    GameAttendance {
        uuid Id PK
        uuid GameId FK
        uuid UserId FK
        uuid MarkedByUserId FK
        varchar Status
        varchar Comment
        timestamptz MarkedAt
    }
    GameHistory {
        uuid Id PK
        uuid GameId FK
        varchar ChangeType
        varchar Description
        uuid ChangedByUserId FK
        varchar OldValuesJson
        varchar NewValuesJson
        timestamptz CreatedAt
    }
    GameParticipantHistory {
        uuid Id PK
        uuid GameId FK
        uuid UserId FK
        varchar FromStatus
        varchar ToStatus
        int QueuePosition
        uuid ChangedByUserId FK
        varchar Reason
        timestamptz CreatedAt
    }
    GameParticipants {
        uuid Id PK
        uuid GameId FK
        uuid UserId FK
        varchar Status
        int QueuePosition
        timestamptz JoinedAt
        timestamptz LeftAt
        varchar CancellationReason
        uuid CancelledByUserId FK
        bool IsLateCancellation
        timestamptz CreatedAt
        timestamptz UpdatedAt
    }
    Games {
        uuid Id PK
        uuid OrganizerId FK
        uuid SportId FK
        uuid VenueId FK
        uuid LevelId FK
        uuid CityId FK
        varchar Name
        varchar CustomAddress
        timestamptz StartDateTimeUtc
        timestamptz EndDateTimeUtc
        varchar TimeZoneId
        int MaxPlayers
        numeric PriceAmount
        varchar Currency
        varchar Description
        varchar Rules
        varchar Visibility
        int CancellationDeadlineHours
        varchar Status
        timestamptz CancelledAt
        varchar CancelReason
        uuid CancelledByUserId FK
        timestamptz CompletedAt
        timestamptz RatingsOpenAt
        uuid TemplateId FK
        timestamptz CreatedAt
        timestamptz UpdatedAt
    }
    GameTemplates {
        uuid Id PK
        uuid OrganizerId FK
        uuid SportId FK
        uuid VenueId FK
        uuid LevelId FK
        uuid CityId FK
        varchar Name
        varchar Description
        varchar Rules
        varchar CustomAddress
        int DurationMinutes
        time StartTimeLocal
        varchar Recurrence
        int DaysOfWeek
        date StartDate
        date EndDate
        int OccurrencesCount
        varchar TimeZoneId
        int MaxPlayers
        numeric PriceAmount
        varchar Currency
        int CancellationDeadlineHours
        varchar Visibility
        varchar Status
        date GeneratedUntil
        timestamptz PausedAt
        timestamptz CreatedAt
        timestamptz UpdatedAt
    }
    ModerationActions {
        uuid Id PK
        uuid UserId FK
        varchar Type
        varchar Reason
        uuid ComplaintId FK
        uuid CreatedByUserId FK
        timestamptz StartsAt
        timestamptz EndsAt
        bool IsActive
        timestamptz CreatedAt
    }
    NotificationPreferences {
        uuid Id PK
        uuid UserId FK
        varchar Type
        varchar Channel
        bool IsEnabled
        timestamptz UpdatedAt
    }
    Notifications {
        uuid Id PK
        uuid UserId FK
        varchar Type
        varchar Title
        varchar Message
        bool IsRead
        timestamptz CreatedAt
        timestamptz ReadAt
        varchar DataJson
        int PushAttempts
        timestamptz PushSentAt
        timestamptz PushNextAttemptAt
        varchar PushError
    }
    PlanEntitlements {
        uuid Id PK
        uuid PlanId FK
        uuid EntitlementId FK
        int LimitValue
        int PeriodDays
    }
    PushDevices {
        uuid Id PK
        uuid UserId FK
        varchar ExpoPushToken
        varchar Platform
        timestamptz RegisteredAt
        timestamptz LastSeenAt
        bool IsActive
    }
    Ratings {
        uuid Id PK
        uuid GameId FK
        uuid FromUserId FK
        uuid ToUserId FK
        int Score
        bool IsVisible
        timestamptz VisibleAt
        timestamptz CreatedAt
    }
    Reviews {
        uuid Id PK
        uuid RatingId FK
        varchar Text
        bool IsHidden
        uuid ModeratedByUserId FK
        varchar ModerationNote
        timestamptz CreatedAt
    }
    Roles {
        uuid Id PK
        varchar Name
        varchar Description
    }
    SportLevels {
        uuid Id PK
        uuid SportId FK
        varchar Name
        varchar Description
        int SortOrder
        bool IsActive
        timestamptz CreatedAt
        timestamptz UpdatedAt
    }
    Sports {
        uuid Id PK
        varchar Code
        varchar Name
        varchar Description
        varchar IconName
        bool IsActive
        int SortOrder
        timestamptz CreatedAt
        timestamptz UpdatedAt
    }
    SubscriptionPlans {
        uuid Id PK
        varchar Code
        varchar Name
        varchar Description
        numeric PriceAmount
        varchar Currency
        varchar BillingPeriod
        bool IsActive
        int SortOrder
        timestamptz CreatedAt
        timestamptz UpdatedAt
    }
    Subscriptions {
        uuid Id PK
        uuid UserId FK
        uuid PlanId FK
        varchar Status
        timestamptz StartedAt
        timestamptz CurrentPeriodStart
        timestamptz CurrentPeriodEnd
        timestamptz CancelledAt
        bool AutoRenew
        varchar Provider
        varchar ExternalId
        timestamptz CreatedAt
        timestamptz UpdatedAt
    }
    SubscriptionUsage {
        uuid Id PK
        uuid SubscriptionId FK
        varchar EntitlementCode
        timestamptz PeriodStart
        int UsedCount
    }
    SystemSettings {
        uuid Id PK
        varchar Key
        text Value
        varchar ValueType
        varchar Description
        timestamptz UpdatedAt
        uuid UpdatedByUserId FK
    }
    UserRoles {
        uuid Id PK
        uuid UserId FK
        uuid RoleId FK
    }
    Users {
        uuid Id PK
        varchar Email
        varchar NormalizedEmail
        varchar PasswordHash
        varchar FirstName
        varchar LastName
        varchar PhotoUrl
        varchar PhoneNumber
        uuid CityId FK
        varchar PreferredLanguage
        varchar Status
        timestamptz EmailConfirmedAt
        timestamptz LastLoginAt
        timestamptz DeletedAt
        timestamptz CreatedAt
        timestamptz UpdatedAt
    }
    UserSessions {
        uuid Id PK
        uuid UserId FK
        varchar RefreshTokenHash
        timestamptz RefreshTokenExpiresAt
        timestamptz CreatedAt
        timestamptz LastUsedAt
        timestamptz RevokedAt
        varchar RevocationReason
        uuid ReplacedBySessionId FK
        varchar DeviceName
        varchar IpAddress
        varchar UserAgent
    }
    UserSports {
        uuid Id PK
        uuid UserId FK
        uuid SportId FK
        uuid LevelId FK
        timestamptz CreatedAt
    }
    UserTokens {
        uuid Id PK
        uuid UserId FK
        varchar Purpose
        varchar TokenHash
        timestamptz ExpiresAt
        timestamptz UsedAt
        timestamptz CreatedAt
    }
    Venues {
        uuid OwnerUserId FK NULL
        uuid Id PK
        uuid CityId FK
        varchar Name
        varchar Address
        float Latitude
        float Longitude
        varchar Description
        varchar ContactInfo
        bool IsActive
        timestamptz CreatedAt
        timestamptz UpdatedAt
    }
    Cities |o--o{ Games : "CityId"
    Cities |o--o{ GameTemplates : "CityId"
    Cities |o--o{ Users : "CityId"
    Cities ||--o{ Venues : "CityId"`r`n    Users |o--o{ Venues : "OwnerUserId"
    Complaints |o--o{ ModerationActions : "ComplaintId"
    Entitlements ||--o{ PlanEntitlements : "EntitlementId"
    Games |o--o{ Complaints : "TargetGameId"
    Games ||--o{ GameAttendance : "GameId"
    Games ||--o{ GameHistory : "GameId"
    Games ||--o{ GameParticipantHistory : "GameId"
    Games ||--o{ GameParticipants : "GameId"
    Games ||--o{ Ratings : "GameId"
    GameTemplates |o--o{ Games : "TemplateId"
    Ratings ||--o| Reviews : "RatingId"
    Roles ||--o{ UserRoles : "RoleId"
    SportLevels |o--o{ Games : "LevelId"
    SportLevels |o--o{ GameTemplates : "LevelId"
    SportLevels |o--o{ UserSports : "LevelId"
    Sports ||--o{ Games : "SportId"
    Sports ||--o{ GameTemplates : "SportId"
    Sports ||--o{ SportLevels : "SportId"
    Sports ||--o{ UserSports : "SportId"
    SubscriptionPlans ||--o{ PlanEntitlements : "PlanId"
    SubscriptionPlans ||--o{ Subscriptions : "PlanId"
    Subscriptions ||--o{ SubscriptionUsage : "SubscriptionId"
    Users |o--o{ AuditLogs : "ActorUserId"
    Users ||--o{ BlacklistEntries : "BlockedUserId, OwnerUserId"
    Users ||--o{ Complaints : "ReporterUserId, ResolvedByUserId, TargetUserId"
    Users ||--o{ GameAttendance : "MarkedByUserId, UserId"
    Users |o--o{ GameHistory : "ChangedByUserId"
    Users ||--o{ GameParticipantHistory : "ChangedByUserId, UserId"
    Users ||--o{ GameParticipants : "CancelledByUserId, UserId"
    Users ||--o{ Games : "CancelledByUserId, OrganizerId"
    Users ||--o{ GameTemplates : "OrganizerId"
    Users ||--o{ ModerationActions : "CreatedByUserId, UserId"
    Users ||--o{ NotificationPreferences : "UserId"
    Users ||--o{ Notifications : "UserId"
    Users ||--o{ PushDevices : "UserId"
    Users ||--o{ Ratings : "FromUserId, ToUserId"
    Users |o--o{ Reviews : "ModeratedByUserId"
    Users ||--o{ Subscriptions : "UserId"
    Users |o--o{ SystemSettings : "UpdatedByUserId"
    Users ||--o{ UserRoles : "UserId"
    Users ||--o{ UserSessions : "UserId"
    Users ||--o{ UserSports : "UserId"
    Users ||--o{ UserTokens : "UserId"
    Venues |o--o{ Games : "VenueId"
    Venues |o--o{ GameTemplates : "VenueId"
    UserSessions |o--o{ UserSessions : "ReplacedBySessionId"
```

## Ключевые связи (текстом)

- `AuditLogs.ActorUserId` → `Users.Id` — ON DELETE RESTRICT
- `BlacklistEntries.BlockedUserId` → `Users.Id` — ON DELETE RESTRICT
- `BlacklistEntries.OwnerUserId` → `Users.Id` — ON DELETE RESTRICT
- `Complaints.ReporterUserId` → `Users.Id` — ON DELETE RESTRICT
- `Complaints.ResolvedByUserId` → `Users.Id` — ON DELETE RESTRICT
- `Complaints.TargetGameId` → `Games.Id` — ON DELETE RESTRICT
- `Complaints.TargetUserId` → `Users.Id` — ON DELETE RESTRICT
- `GameAttendance.GameId` → `Games.Id` — ON DELETE CASCADE
- `GameAttendance.MarkedByUserId` → `Users.Id` — ON DELETE RESTRICT
- `GameAttendance.UserId` → `Users.Id` — ON DELETE RESTRICT
- `GameHistory.ChangedByUserId` → `Users.Id` — ON DELETE RESTRICT
- `GameHistory.GameId` → `Games.Id` — ON DELETE CASCADE
- `GameParticipantHistory.ChangedByUserId` → `Users.Id` — ON DELETE RESTRICT
- `GameParticipantHistory.GameId` → `Games.Id` — ON DELETE CASCADE
- `GameParticipantHistory.UserId` → `Users.Id` — ON DELETE RESTRICT
- `GameParticipants.CancelledByUserId` → `Users.Id` — ON DELETE RESTRICT
- `GameParticipants.GameId` → `Games.Id` — ON DELETE CASCADE
- `GameParticipants.UserId` → `Users.Id` — ON DELETE RESTRICT
- `Games.CancelledByUserId` → `Users.Id` — ON DELETE RESTRICT
- `Games.CityId` → `Cities.Id` — ON DELETE RESTRICT
- `Games.LevelId` → `SportLevels.Id` — ON DELETE RESTRICT
- `Games.OrganizerId` → `Users.Id` — ON DELETE RESTRICT
- `Games.SportId` → `Sports.Id` — ON DELETE RESTRICT
- `Games.TemplateId` → `GameTemplates.Id` — ON DELETE RESTRICT
- `Games.VenueId` → `Venues.Id` — ON DELETE RESTRICT
- `GameTemplates.CityId` → `Cities.Id` — ON DELETE RESTRICT
- `GameTemplates.LevelId` → `SportLevels.Id` — ON DELETE RESTRICT
- `GameTemplates.OrganizerId` → `Users.Id` — ON DELETE RESTRICT
- `GameTemplates.SportId` → `Sports.Id` — ON DELETE RESTRICT
- `GameTemplates.VenueId` → `Venues.Id` — ON DELETE RESTRICT
- `ModerationActions.ComplaintId` → `Complaints.Id` — ON DELETE RESTRICT
- `ModerationActions.CreatedByUserId` → `Users.Id` — ON DELETE RESTRICT
- `ModerationActions.UserId` → `Users.Id` — ON DELETE RESTRICT
- `NotificationPreferences.UserId` → `Users.Id` — ON DELETE RESTRICT
- `Notifications.UserId` → `Users.Id` — ON DELETE RESTRICT
- `PlanEntitlements.EntitlementId` → `Entitlements.Id` — ON DELETE RESTRICT
- `PlanEntitlements.PlanId` → `SubscriptionPlans.Id` — ON DELETE CASCADE
- `PushDevices.UserId` → `Users.Id` — ON DELETE RESTRICT
- `Ratings.FromUserId` → `Users.Id` — ON DELETE RESTRICT
- `Ratings.GameId` → `Games.Id` — ON DELETE RESTRICT
- `Ratings.ToUserId` → `Users.Id` — ON DELETE RESTRICT
- `Reviews.ModeratedByUserId` → `Users.Id` — ON DELETE RESTRICT
- `Reviews.RatingId` → `Ratings.Id` — ON DELETE CASCADE
- `SportLevels.SportId` → `Sports.Id` — ON DELETE RESTRICT
- `Subscriptions.PlanId` → `SubscriptionPlans.Id` — ON DELETE RESTRICT
- `Subscriptions.UserId` → `Users.Id` — ON DELETE RESTRICT
- `SubscriptionUsage.SubscriptionId` → `Subscriptions.Id` — ON DELETE CASCADE
- `SystemSettings.UpdatedByUserId` → `Users.Id` — ON DELETE RESTRICT
- `UserRoles.RoleId` → `Roles.Id` — ON DELETE RESTRICT
- `UserRoles.UserId` → `Users.Id` — ON DELETE RESTRICT
- `Users.CityId` → `Cities.Id` — ON DELETE RESTRICT
- `UserSessions.UserId` → `Users.Id` — ON DELETE RESTRICT
- `UserSports.LevelId` → `SportLevels.Id` — ON DELETE RESTRICT
- `UserSports.SportId` → `Sports.Id` — ON DELETE RESTRICT
- `UserSports.UserId` → `Users.Id` — ON DELETE RESTRICT
- `UserTokens.UserId` → `Users.Id` — ON DELETE RESTRICT
- `Venues.CityId` → `Cities.Id` — ON DELETE RESTRICT

## Сводка

- Таблиц: 31; внешних ключей: 58; индексов: 134; CHECK-ограничений: 14.
- `SystemSettings` — независимая key/value-таблица без FK.
- `AuditLogs.ActorUserId` — nullable FK: системные действия пишутся без актора.
