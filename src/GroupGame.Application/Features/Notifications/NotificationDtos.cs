using System.Text.Json;
using GroupGame.Application.Common;
using GroupGame.Domain.Enums;

namespace GroupGame.Application.Features.Notifications;

/// <summary>Contract of the notification API (docs/API.md §Уведомления).</summary>
public sealed record NotificationDto(Guid Id, NotificationType Type, string Title, string Message, bool IsRead,
    DateTimeOffset CreatedAt, DateTimeOffset? ReadAt, JsonElement? Data);

public sealed record UnreadCountDto(int Count);

public sealed record NotificationChannelPreferencesDto(bool Push, bool Email, bool InApp);

public sealed record NotificationPreferencesDto(bool PushEnabled, bool EmailEnabled,
    IReadOnlyDictionary<string, NotificationChannelPreferencesDto> PerType);

public sealed record NotificationChannelUpdateDto(bool? Push, bool? Email, bool? InApp);

public sealed record UpdateNotificationPreferencesRequest(bool? PushEnabled, bool? EmailEnabled,
    Dictionary<string, NotificationChannelUpdateDto>? PerType);

public sealed record PushDeviceDto(Guid Id, string ExpoPushToken, string? Platform,
    DateTimeOffset RegisteredAt, DateTimeOffset? LastSeenAt, bool IsActive);

public sealed record RegisterPushDeviceRequest(string? ExpoPushToken, string? Platform);

public sealed record AdminNotificationDto(Guid Id, Guid UserId, string? UserDisplayName, string? UserEmail,
    NotificationType Type, string Title, string Message, bool IsRead, DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt, int PushAttempts, DateTimeOffset? PushSentAt, DateTimeOffset? PushNextAttemptAt,
    string? PushError);

public sealed record BroadcastNotificationRequest(IReadOnlyList<Guid>? UserIds, string? Role,
    NotificationType Type, string? Title, string? Message);

public sealed record BroadcastResultDto(int Recipients, int Created);

/// <summary>Pure mapping helpers (unit-tested without a database).</summary>
public static class NotificationMappings
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static NotificationDto ToDto(Domain.Entities.Notification notification) => new(
        notification.Id,
        notification.Type,
        notification.Title,
        notification.Message,
        notification.IsRead,
        notification.CreatedAt,
        notification.ReadAt,
        ParseData(notification.DataJson));

    public static JsonElement? ParseData(string? dataJson)
    {
        if (string.IsNullOrWhiteSpace(dataJson)) return null;
        try
        {
            using var document = JsonDocument.Parse(dataJson);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static NotificationPreferencesDto ToDto(UserNotificationPreferences preferences) => new(
        preferences.PushEnabled,
        preferences.EmailEnabled,
        NotificationPreferenceRules.AllTypes.ToDictionary(
            type => type.ToString(),
            type =>
            {
                var channel = preferences.For(type);
                return new NotificationChannelPreferencesDto(channel.Push, channel.Email, channel.InApp);
            }));

    public static string? NormalizePlatform(string? platform)
    {
        if (string.IsNullOrWhiteSpace(platform)) return null;
        var normalized = platform.Trim().ToLowerInvariant();
        return normalized switch
        {
            "ios" or "android" or "web" => normalized,
            _ => throw AppExceptions.Validation("platform должен быть одним из: ios, android, web.")
        };
    }
}
