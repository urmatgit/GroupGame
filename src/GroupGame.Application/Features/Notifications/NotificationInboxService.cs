using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Notifications;

/// <summary>
/// Notification inbox, user preferences and push-device registration.
/// Reading respects per-type in-app preferences; preferences respect the global push/e-mail master
/// switches (stored via <see cref="NotificationPreferencesStore"/>, see ТЗ §16 and BUSINESS_RULES R40–R42).
/// </summary>
public sealed class NotificationInboxService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLogger _audit;

    public NotificationInboxService(IAppDbContext db, IClock clock, ICurrentUser currentUser, IAuditLogger audit)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _audit = audit;
    }

    // ---------------------------------------------------------------- inbox

    public async Task<PagedResult<NotificationDto>> GetAsync(Guid userId, PageQuery page, bool unreadOnly,
        NotificationType? type, CancellationToken cancellationToken = default)
    {
        var preferences = await NotificationPreferencesStore.LoadAsync(_db, userId, cancellationToken);
        var hiddenTypes = NotificationPreferenceRules.AllTypes
            .Where(t => !preferences.IsEnabled(t, NotificationChannel.InApp))
            .ToArray();

        var query = _db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        if (hiddenTypes.Length > 0) query = query.Where(n => !hiddenTypes.Contains(n.Type));
        if (unreadOnly) query = query.Where(n => !n.IsRead);
        if (type is not null) query = query.Where(n => n.Type == type);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return PagedResult<NotificationDto>.Create(items.Select(NotificationMappings.ToDto).ToArray(), total, page);
    }

    public async Task<UnreadCountDto> GetUnreadCountAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        var preferences = await NotificationPreferencesStore.LoadAsync(_db, userId, cancellationToken);
        var hiddenTypes = NotificationPreferenceRules.AllTypes
            .Where(t => !preferences.IsEnabled(t, NotificationChannel.InApp))
            .ToArray();

        var query = _db.Notifications.AsNoTracking().Where(n => n.UserId == userId && !n.IsRead);
        if (hiddenTypes.Length > 0) query = query.Where(n => !hiddenTypes.Contains(n.Type));

        return new UnreadCountDto(await query.CountAsync(cancellationToken));
    }

    public async Task<NotificationDto> MarkReadAsync(Guid userId, Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var notification = await _db.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, cancellationToken)
            ?? throw AppExceptions.NotFound("Уведомление не найдено.");

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = _clock.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
        }

        return NotificationMappings.ToDto(notification);
    }

    public async Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var pending = await _db.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ToListAsync(cancellationToken);

        foreach (var notification in pending)
        {
            notification.IsRead = true;
            notification.ReadAt = now;
        }

        if (pending.Count > 0) await _db.SaveChangesAsync(cancellationToken);
        return pending.Count;
    }

    // ---------------------------------------------------------------- preferences

    public async Task<NotificationPreferencesDto> GetPreferencesAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        var preferences = await NotificationPreferencesStore.LoadAsync(_db, userId, cancellationToken);
        return NotificationMappings.ToDto(preferences);
    }

    public async Task<NotificationPreferencesDto> UpdatePreferencesAsync(Guid userId,
        UpdateNotificationPreferencesRequest request, CancellationToken cancellationToken = default)
    {
        var updates = new Dictionary<NotificationType, ChannelPreference?>();
        foreach (var (rawType, update) in request.PerType ?? new Dictionary<string, NotificationChannelUpdateDto>())
        {
            if (!NotificationPreferenceRules.TryParseType(rawType, out var type))
            {
                throw AppExceptions.Validation($"Неизвестный тип уведомления: «{rawType}».");
            }

            if (update is null) continue;
            updates[type] = new ChannelPreference(update.Push ?? true, update.Email ?? true, update.InApp ?? true);
        }

        var current = await NotificationPreferencesStore.LoadAsync(_db, userId, cancellationToken);
        var merged = await NotificationPreferencesStore.UpdateAsync(_db, userId, current, request.PushEnabled,
            request.EmailEnabled, updates, _clock.UtcNow, userId, cancellationToken);

        return NotificationMappings.ToDto(merged);
    }

    // ---------------------------------------------------------------- push devices

    public async Task<PushDeviceDto> RegisterDeviceAsync(Guid userId, RegisterPushDeviceRequest request,
        CancellationToken cancellationToken = default)
    {
        var token = (request.ExpoPushToken ?? string.Empty).Trim();
        if (token.Length < 10 || token.Length > 512)
        {
            throw AppExceptions.Validation("expoPushToken обязателен и должен быть корректным Expo-токеном.");
        }

        var platform = NotificationMappings.NormalizePlatform(request.Platform);
        var now = _clock.UtcNow;

        // A token is globally unique per installation: re-registering from another account reassigns it.
        var device = await _db.PushDevices.FirstOrDefaultAsync(d => d.ExpoPushToken == token, cancellationToken);
        if (device is null)
        {
            device = new PushDevice
            {
                UserId = userId,
                ExpoPushToken = token,
                Platform = platform,
                RegisteredAt = now,
                LastSeenAt = now,
                IsActive = true
            };
            _db.PushDevices.Add(device);
        }
        else
        {
            device.UserId = userId;
            device.Platform = platform;
            device.IsActive = true;
            device.LastSeenAt = now;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(device);
    }

    public async Task RemoveDeviceAsync(Guid userId, Guid deviceId, CancellationToken cancellationToken = default)
    {
        var device = await _db.PushDevices
            .FirstOrDefaultAsync(d => d.Id == deviceId && d.UserId == userId, cancellationToken)
            ?? throw AppExceptions.NotFound("Устройство не найдено.");
        _db.PushDevices.Remove(device);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveDeviceByTokenAsync(Guid userId, string? expoPushToken,
        CancellationToken cancellationToken = default)
    {
        var token = (expoPushToken ?? string.Empty).Trim();
        if (token.Length == 0) throw AppExceptions.Validation("Параметр expoPushToken обязателен.");

        var device = await _db.PushDevices
            .FirstOrDefaultAsync(d => d.ExpoPushToken == token && d.UserId == userId, cancellationToken)
            ?? throw AppExceptions.NotFound("Устройство не найдено.");
        _db.PushDevices.Remove(device);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PushDeviceDto>> GetDevicesAsync(Guid userId,
        CancellationToken cancellationToken = default) =>
        await _db.PushDevices.AsNoTracking()
            .Where(d => d.UserId == userId)
            .OrderByDescending(d => d.LastSeenAt ?? d.RegisteredAt)
            .Select(d => new PushDeviceDto(d.Id, d.ExpoPushToken, d.Platform, d.RegisteredAt, d.LastSeenAt,
                d.IsActive))
            .ToListAsync(cancellationToken);

    private static PushDeviceDto ToDto(PushDevice device) => new(device.Id, device.ExpoPushToken,
        device.Platform, device.RegisteredAt, device.LastSeenAt, device.IsActive);

    // ---------------------------------------------------------------- admin journal & broadcast

    public async Task<PagedResult<AdminNotificationDto>> GetJournalAsync(PageQuery page, Guid? userId,
        NotificationType? type, bool? isRead, DateTimeOffset? from, DateTimeOffset? to,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Notifications.AsNoTracking();
        if (userId is not null) query = query.Where(n => n.UserId == userId);
        if (type is not null) query = query.Where(n => n.Type == type);
        if (isRead is not null) query = query.Where(n => n.IsRead == isRead);
        if (from is not null) query = query.Where(n => n.CreatedAt >= from);
        if (to is not null) query = query.Where(n => n.CreatedAt <= to);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(n => new AdminNotificationDto(n.Id, n.UserId,
                n.User.FirstName + " " + n.User.LastName, n.User.Email, n.Type, n.Title, n.Message, n.IsRead,
                n.CreatedAt, n.ReadAt, n.PushAttempts, n.PushSentAt, n.PushNextAttemptAt, n.PushError))
            .ToListAsync(cancellationToken);

        return PagedResult<AdminNotificationDto>.Create(items, total, page);
    }

    /// <summary>Admin broadcast: explicit user ids or every user of a system role (AuditLog recorded).</summary>
    public async Task<BroadcastResultDto> BroadcastAsync(BroadcastNotificationRequest request,
        INotificationService notifications, CancellationToken cancellationToken = default)
    {
        var title = (request.Title ?? string.Empty).Trim();
        var message = (request.Message ?? string.Empty).Trim();
        if (title.Length == 0) throw AppExceptions.Validation("Поле title обязательно.");
        if (message.Length == 0) throw AppExceptions.Validation("Поле message обязательно.");

        List<Guid> recipients;
        if (request.UserIds is { Count: > 0 })
        {
            var requested = request.UserIds.Where(id => id != Guid.Empty).Distinct().ToArray();
            recipients = await _db.Users.AsNoTracking()
                .Where(u => requested.Contains(u.Id))
                .Select(u => u.Id)
                .ToListAsync(cancellationToken);
        }
        else
        {
            var role = (request.Role ?? string.Empty).Trim();
            if (!SystemRoles.All.Contains(role, StringComparer.OrdinalIgnoreCase))
            {
                throw AppExceptions.Validation(
                    "Укажите userIds или role (User, Moderator, Administrator).");
            }

            recipients = await _db.UserRoles.AsNoTracking()
                .Where(ur => ur.Role.Name == role)
                .Select(ur => ur.UserId)
                .Distinct()
                .ToListAsync(cancellationToken);
        }

        if (recipients.Count == 0)
        {
            throw AppExceptions.Validation("Не найдено получателей для рассылки.");
        }

        await notifications.NotifyManyAsync(recipients, request.Type, title, message, null, cancellationToken);
        await _audit.LogAsync("notifications.broadcast", "Notification", null,
            JsonSerializer.Serialize(new
            {
                type = request.Type.ToString(),
                role = request.Role,
                count = recipients.Count,
                title
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web)), cancellationToken);

        return new BroadcastResultDto(recipients.Count, recipients.Count);
    }
}
