using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Notifications;

/// <summary>
/// Persistence of the per-user notification settings.
/// The per-type/per-channel matrix lives in <see cref="NotificationPreference"/> rows; the two global
/// master switches ("pushEnabled"/"emailEnabled") are stored as one JSON row in the generic
/// <c>SystemSettings</c> table scoped by the <see cref="UserPreferencesKeyPrefix"/> key prefix.
/// This keeps the domain model untouched (no extra column) while still allowing the user to turn push
/// and e-mail off globally without losing in-app notifications (ТЗ §16, BUSINESS_RULES R42).
/// </summary>
public static class NotificationPreferencesStore
{
    public const string UserPreferencesKeyPrefix = "notifications.user_preferences.";

    public const string UserPreferencesDescription = "Персональные настройки уведомлений (глобальные переключатели)";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record GlobalPreferences(bool PushEnabled, bool EmailEnabled);

    public static string GlobalKey(Guid userId) => $"{UserPreferencesKeyPrefix}{userId:N}";

    /// <summary>True when the setting row belongs to a single user and must stay out of the admin panel.</summary>
    public static bool IsUserScopedKey(string key) =>
        key.StartsWith(UserPreferencesKeyPrefix, StringComparison.Ordinal);

    public static async Task<UserNotificationPreferences> LoadAsync(IAppDbContext db, Guid userId,
        CancellationToken cancellationToken = default)
    {
        var rows = await db.NotificationPreferences.AsNoTracking()
            .Where(p => p.UserId == userId)
            .ToListAsync(cancellationToken);

        var key = GlobalKey(userId);
        var raw = await db.SystemSettings.AsNoTracking()
            .Where(s => s.Key == key)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(cancellationToken);

        var global = ParseGlobal(raw);
        return NotificationPreferenceRules.Create(global.PushEnabled, global.EmailEnabled, rows);
    }

    public static async Task<IReadOnlyDictionary<Guid, UserNotificationPreferences>> LoadManyAsync(
        IAppDbContext db, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var distinct = userIds.Distinct().ToArray();
        if (distinct.Length == 0) return new Dictionary<Guid, UserNotificationPreferences>();

        var rows = await db.NotificationPreferences.AsNoTracking()
            .Where(p => distinct.Contains(p.UserId))
            .ToListAsync(cancellationToken);

        var keys = distinct.Select(GlobalKey).ToArray();
        var settings = await db.SystemSettings.AsNoTracking()
            .Where(s => keys.Contains(s.Key))
            .ToDictionaryAsync(s => s.Key, s => s.Value, cancellationToken);

        var rowsByUser = rows.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.ToList());
        var result = new Dictionary<Guid, UserNotificationPreferences>(distinct.Length);
        foreach (var userId in distinct)
        {
            var global = ParseGlobal(settings.GetValueOrDefault(GlobalKey(userId)));
            result[userId] = NotificationPreferenceRules.Create(global.PushEnabled, global.EmailEnabled,
                rowsByUser.TryGetValue(userId, out var userRows) ? userRows : []);
        }

        return result;
    }

    /// <summary>
    /// Applies a partial update to the stored preferences and persists the touched rows.
    /// Only explicitly submitted types/channels are written, so a single toggle never rewrites the matrix.
    /// </summary>
    public static async Task<UserNotificationPreferences> UpdateAsync(IAppDbContext db, Guid userId,
        UserNotificationPreferences current, bool? pushEnabled, bool? emailEnabled,
        IReadOnlyDictionary<NotificationType, ChannelPreference?> typeUpdates, DateTimeOffset now,
        Guid? updatedByUserId, CancellationToken cancellationToken = default)
    {
        var merged = NotificationPreferenceRules.Merge(current, pushEnabled, emailEnabled, typeUpdates);

        if (pushEnabled is not null || emailEnabled is not null)
        {
            var key = GlobalKey(userId);
            var setting = await db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
            var value = JsonSerializer.Serialize(
                new GlobalPreferences(merged.PushEnabled, merged.EmailEnabled), JsonOptions);
            if (setting is null)
            {
                db.SystemSettings.Add(new SystemSetting
                {
                    Key = key,
                    Value = value,
                    ValueType = SystemSettingValueType.Json,
                    Description = UserPreferencesDescription,
                    UpdatedAt = now,
                    UpdatedByUserId = updatedByUserId
                });
            }
            else
            {
                setting.Value = value;
                setting.ValueType = SystemSettingValueType.Json;
                setting.UpdatedAt = now;
                setting.UpdatedByUserId = updatedByUserId;
            }
        }

        if (typeUpdates.Count > 0)
        {
            var types = typeUpdates.Keys.ToArray();
            var existing = await db.NotificationPreferences
                .Where(p => p.UserId == userId && types.Contains(p.Type))
                .ToListAsync(cancellationToken);

            foreach (var type in types)
            {
                var preference = merged.For(type);
                foreach (var channel in NotificationPreferenceRules.AllChannels)
                {
                    var isEnabled = preference.For(channel);
                    var row = existing.FirstOrDefault(r => r.Type == type && r.Channel == channel);
                    if (row is null)
                    {
                        db.NotificationPreferences.Add(new NotificationPreference
                        {
                            UserId = userId,
                            Type = type,
                            Channel = channel,
                            IsEnabled = isEnabled,
                            UpdatedAt = now
                        });
                    }
                    else if (row.IsEnabled != isEnabled)
                    {
                        row.IsEnabled = isEnabled;
                        row.UpdatedAt = now;
                    }
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return merged;
    }

    private static GlobalPreferences ParseGlobal(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new GlobalPreferences(true, true);
        try
        {
            var parsed = JsonSerializer.Deserialize<GlobalPreferences>(raw, JsonOptions);
            return parsed ?? new GlobalPreferences(true, true);
        }
        catch (JsonException)
        {
            return new GlobalPreferences(true, true);
        }
    }
}
