using GroupGame.Domain.Enums;

namespace GroupGame.Application.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

/// <summary>Server-side identity resolved from the validated JWT. Never trust client-sent data.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    string? Email { get; }
    bool IsAuthenticated { get; }
    IReadOnlyCollection<string> Roles { get; }
    bool IsInRole(string role);
    Guid RequireUserId();
}

public static class SystemRoles
{
    public const string User = "User";
    public const string Moderator = "Moderator";
    public const string Administrator = "Administrator";

    public static readonly IReadOnlyCollection<string> All = new[] { User, Moderator, Administrator };
}

public static class EntitlementCodes
{
    public const string CreateGame = "CREATE_GAME";
    public const string CreateRecurringGame = "CREATE_RECURRING_GAME";
    public const string AdvancedSearch = "ADVANCED_SEARCH";
    public const string AdvancedStatistics = "ADVANCED_STATISTICS";

    public static readonly IReadOnlyCollection<string> All = new[]
    {
        CreateGame, CreateRecurringGame, AdvancedSearch, AdvancedStatistics
    };
}

public static class SystemSettingKeys
{
    public const string DefaultCancellationDeadlineHours = "games.cancellation_deadline_hours";
    public const string RatingWindowHours = "ratings.window_hours";
    public const string DefaultMaxPlayers = "games.default_max_players";
    public const string NoShowLimitPerMonth = "attendance.no_show_limit_per_month";
    public const string TemplateHorizonDays = "templates.horizon_days";
    public const string ReminderHours = "notifications.reminder_hours";
    public const string PushEnabled = "notifications.push_enabled";
    public const string SupportEmail = "platform.support_email";
    public const string DefaultCurrency = "platform.default_currency";
    public const string DefaultTimeZone = "platform.default_timezone";
}

/// <summary>Writes an immutable audit record for every privileged action.</summary>
public interface IAuditLogger
{
    Task LogAsync(string action, string entityType, Guid? entityId, string? detailsJson = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Typed access to the key/value system settings edited in the admin panel.</summary>
public interface ISystemSettings
{
    Task<string?> GetStringAsync(string key, CancellationToken cancellationToken = default);
    Task<int> GetIntAsync(string key, int fallback, CancellationToken cancellationToken = default);
    Task<decimal> GetDecimalAsync(string key, decimal fallback, CancellationToken cancellationToken = default);
    Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken cancellationToken = default);
    Task SetAsync(string key, string value, SystemSettingValueType type, Guid? updatedByUserId,
        CancellationToken cancellationToken = default);
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken = default);
}

public interface IFileStorage
{
    /// <summary>Stores an uploaded image and returns its public URL.</summary>
    Task<string> SaveImageAsync(Stream content, string fileName, string contentType, Guid ownerUserId,
        CancellationToken cancellationToken = default);

    /// <summary>Deletes a previously stored upload if it belongs to our uploads directory.</summary>
    Task DeleteAsync(string? publicUrl, CancellationToken cancellationToken = default);
}
