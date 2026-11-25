using GroupGame.Domain.Common;
using GroupGame.Domain.Enums;

namespace GroupGame.Domain.Entities;

public class Notification : Entity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public NotificationType Type { get; set; }
    public string Title { get; set; } = null!;
    public string Message { get; set; } = null!;
    public bool IsRead { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReadAt { get; set; }
    /// <summary>Optional JSON payload for deep links, e.g. {"gameId":"..."}.</summary>
    public string? DataJson { get; set; }
    public int PushAttempts { get; set; }
    public DateTimeOffset? PushSentAt { get; set; }
    public DateTimeOffset? PushNextAttemptAt { get; set; }
    public string? PushError { get; set; }
}

public class NotificationPreference : Entity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public NotificationType Type { get; set; }
    public NotificationChannel Channel { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Key/value platform configuration editable from the admin panel.</summary>
public class SystemSetting : Entity
{
    public string Key { get; set; } = null!;
    public string Value { get; set; } = null!;
    public SystemSettingValueType ValueType { get; set; } = SystemSettingValueType.String;
    public string? Description { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? UpdatedByUserId { get; set; }
}

/// <summary>Device push token used by the Expo push service.</summary>
public class PushDevice : Entity
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string ExpoPushToken { get; set; } = null!;
    public string? Platform { get; set; }
    public DateTimeOffset RegisteredAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastSeenAt { get; set; }
    public bool IsActive { get; set; } = true;
}
