using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Notifications;

/// <summary>
/// One persisted per-type/per-channel preference (a projection of <see cref="NotificationPreference"/>
/// that is cheap to unit-test without a database).
/// </summary>
public sealed record NotificationPreferenceRow(NotificationType Type, NotificationChannel Channel, bool IsEnabled);

/// <summary>Enabled channels for a single notification type.</summary>
public sealed record ChannelPreference(bool Push, bool Email, bool InApp)
{
    public static ChannelPreference Enabled { get; } = new(true, true, true);

    public bool For(NotificationChannel channel) => channel switch
    {
        NotificationChannel.Push => Push,
        NotificationChannel.Email => Email,
        NotificationChannel.InApp => InApp,
        _ => false
    };
}

/// <summary>
/// Effective notification preferences of one user: global master switches plus the per-type matrix.
/// Missing rows mean "enabled" — the default for a new account (ТЗ §16, BUSINESS_RULES R40–R42).
/// </summary>
public sealed record UserNotificationPreferences(
    bool PushEnabled,
    bool EmailEnabled,
    IReadOnlyDictionary<NotificationType, ChannelPreference> PerType)
{
    public static UserNotificationPreferences Default { get; } =
        new(true, true, new Dictionary<NotificationType, ChannelPreference>());

    public ChannelPreference For(NotificationType type) =>
        PerType.TryGetValue(type, out var preference) ? preference : ChannelPreference.Enabled;

    public bool IsEnabled(NotificationType type, NotificationChannel channel) => channel switch
    {
        NotificationChannel.Push => PushEnabled && For(type).Push,
        NotificationChannel.Email => EmailEnabled && For(type).Email,
        NotificationChannel.InApp => For(type).InApp,
        _ => false
    };
}

/// <summary>
/// Pure notification-preference rules shared by the API handlers and the push dispatcher.
/// Kept free of EF Core so it can be exhaustively unit-tested.
/// </summary>
public static class NotificationPreferenceRules
{
    /// <summary>Every notification type of the contract, in declaration order.</summary>
    public static IReadOnlyList<NotificationType> AllTypes { get; } = Enum.GetValues<NotificationType>();

    public static IReadOnlyList<NotificationChannel> AllChannels { get; } =
        new[] { NotificationChannel.InApp, NotificationChannel.Push, NotificationChannel.Email };

    /// <summary>All user-controllable types (the admin-only broadcast is just a notification row).</summary>
    public static bool IsKnownType(NotificationType type) => Enum.IsDefined(type);

    public static bool TryParseType(string? raw, out NotificationType type) =>
        Enum.TryParse(raw, ignoreCase: true, out type) && Enum.IsDefined(type);

    public static bool TryParseChannel(string? raw, out NotificationChannel channel) =>
        Enum.TryParse(raw, ignoreCase: true, out channel) && Enum.IsDefined(channel);

    /// <summary>Builds effective preferences from persisted rows (global switches come from settings).</summary>
    public static UserNotificationPreferences Create(bool pushEnabled, bool emailEnabled,
        IEnumerable<NotificationPreferenceRow> rows)
    {
        var perType = new Dictionary<NotificationType, ChannelPreference>();
        foreach (var group in rows.GroupBy(r => r.Type))
        {
            var push = group.Where(r => r.Channel == NotificationChannel.Push)
                .Select(r => r.IsEnabled).DefaultIfEmpty(true).First();
            var email = group.Where(r => r.Channel == NotificationChannel.Email)
                .Select(r => r.IsEnabled).DefaultIfEmpty(true).First();
            var inApp = group.Where(r => r.Channel == NotificationChannel.InApp)
                .Select(r => r.IsEnabled).DefaultIfEmpty(true).First();
            perType[group.Key] = new ChannelPreference(push, email, inApp);
        }

        return new UserNotificationPreferences(pushEnabled, emailEnabled, perType);
    }

    public static UserNotificationPreferences Create(bool pushEnabled, bool emailEnabled,
        IEnumerable<NotificationPreference> rows) =>
        Create(pushEnabled, emailEnabled,
            rows.Select(r => new NotificationPreferenceRow(r.Type, r.Channel, r.IsEnabled)));

    /// <summary>Applies a partial update (null = keep the current value) and returns the new state.</summary>
    public static UserNotificationPreferences Merge(UserNotificationPreferences current,
        bool? pushEnabled, bool? emailEnabled,
        IReadOnlyDictionary<NotificationType, ChannelPreference?> typeUpdates)
    {
        var perType = new Dictionary<NotificationType, ChannelPreference>(current.PerType);
        foreach (var (type, update) in typeUpdates)
        {
            var existing = perType.TryGetValue(type, out var value) ? value : ChannelPreference.Enabled;
            perType[type] = new ChannelPreference(
                update?.Push ?? existing.Push,
                update?.Email ?? existing.Email,
                update?.InApp ?? existing.InApp);
        }

        return new UserNotificationPreferences(
            pushEnabled ?? current.PushEnabled,
            emailEnabled ?? current.EmailEnabled,
            perType);
    }

    /// <summary>Push is queued only when the platform switch, the user's master switch and the type allow it.</summary>
    public static bool ShouldQueuePush(bool platformPushEnabled, UserNotificationPreferences preferences,
        NotificationType type) =>
        platformPushEnabled && preferences.IsEnabled(type, NotificationChannel.Push);

    public static bool ShouldSendEmail(UserNotificationPreferences preferences, NotificationType type) =>
        preferences.IsEnabled(type, NotificationChannel.Email);

    /// <summary>In-app rows are mandatory by default; the user may explicitly opt out of a type.</summary>
    public static bool ShouldPersistInApp(UserNotificationPreferences preferences, NotificationType type) =>
        preferences.IsEnabled(type, NotificationChannel.InApp);
}
