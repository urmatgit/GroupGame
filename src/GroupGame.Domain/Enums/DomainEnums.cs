namespace GroupGame.Domain.Enums;

public enum AccountStatus
{
    Active = 0,
    Suspended = 1,
    Blocked = 2,
    Deleted = 3
}

public enum UserTokenPurpose
{
    EmailConfirmation = 0,
    PasswordReset = 1
}

public enum GameStatus
{
    Draft = 0,
    Open = 1,
    Full = 2,
    InProgress = 3,
    Completed = 4,
    Cancelled = 5
}

public enum GameVisibility
{
    Public = 0,
    Unlisted = 1,
    Private = 2
}

/// <summary>Формат события: игра, тренировка, отдых (пикник и т.п.) или встреча/обсуждение.</summary>
public enum GameFormat
{
    Game = 0,
    Training = 1,
    Leisure = 2,
    Meetup = 3,
    Tournament = 4
}

public enum ParticipantStatus
{
    Main = 0,
    Waitlist = 1,
    Cancelled = 2,
    Removed = 3
}

public enum AttendanceStatus
{
    Attended = 0,
    NoShow = 1,
    Excused = 2
}

public enum GameSortField
{
    StartAt = 0,
    Distance = 1,
    CreatedAt = 2,
    Popularity = 3
}

public enum GameChangeType
{
    Created = 0,
    Updated = 1,
    TimeChanged = 2,
    PlaceChanged = 3,
    PriceChanged = 4,
    Cancelled = 5,
    Completed = 6,
    ParticipantReported = 7,
    ParticipantPromoted = 8,
    StatusRecalculated = 9
}

public enum TemplateStatus
{
    Active = 0,
    Paused = 1,
    Archived = 2
}

public enum RecurrenceType
{
    Daily = 0,
    Weekly = 1,
    SelectedDays = 2
}

public enum ComplaintTargetType
{
    User = 0,
    Game = 1
}

public enum ComplaintCategory
{
    NoShow = 0,
    Insult = 1,
    AggressiveBehavior = 2,
    Fraud = 3,
    InappropriateContent = 4,
    Other = 5
}

public enum ComplaintStatus
{
    New = 0,
    InReview = 1,
    Resolved = 2,
    Rejected = 3
}

public enum ModerationResolution
{
    None = 0,
    Warning = 1,
    Restriction = 2,
    TemporaryBlock = 3,
    PermanentBlock = 4,
    GameCancelled = 5
}

public enum ModerationActionType
{
    Warning = 0,
    Restriction = 1,
    TemporaryBlock = 2,
    PermanentBlock = 3,
    AccountRestored = 4
}

public enum SubscriptionStatus
{
    Pending = 0,
    Active = 1,
    Cancelled = 2,
    Expired = 3,

    /// <summary>Приостановлена вручную администратором: права не действуют, период сохраняется.</summary>
    Suspended = 4,

    /// <summary>Оплата симулирована/проведена, ожидает подтверждения администратора.</summary>
    PendingApproval = 5
}

public enum BillingPeriod
{
    Month = 0,
    Year = 1
}

public enum PaymentProvider
{
    Manual = 0,
    GooglePlay = 1,
    Apple = 2,
    Web = 3,

    /// <summary>Встроенный симулятор оплаты (заменяется реальным провайдером через IPaymentGateway).</summary>
    Simulated = 4
}

public enum NotificationType
{
    JoinConfirmed = 0,
    WaitlistJoined = 1,
    PromotedFromWaitlist = 2,
    GameCancelled = 3,
    GameChanged = 4,
    Reminder24h = 5,
    Reminder3h = 6,
    RatingsOpen = 7,
    NewRating = 8,
    SubscriptionChanged = 9,
    ModerationAction = 10,
    ComplaintResolved = 11,
    GameFull = 12,
    RemovedFromGame = 13,
    AttendanceMarked = 14,

    /// <summary>Организатору: участник записался в игру или в резерв.</summary>
    ParticipantJoined = 15,

    /// <summary>Организатору: участник отменил участие (включая позднюю отмену).</summary>
    ParticipantLeft = 16,

    /// <summary>Участнику: игра начнётся примерно через 12 часов (задача напоминаний).</summary>
    Reminder12h = 17
}

public enum NotificationChannel
{
    InApp = 0,
    Push = 1,
    Email = 2
}

public enum SystemSettingValueType
{
    String = 0,
    Integer = 1,
    Decimal = 2,
    Boolean = 3,
    Json = 4
}
