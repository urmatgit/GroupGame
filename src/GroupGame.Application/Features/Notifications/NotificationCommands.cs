using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Notifications;

/// <summary>Отметить конкретное уведомление прочитанным (идемпотентно).</summary>
public sealed record MarkNotificationReadCommand(Guid NotificationId) : ICommand<NotificationDto>;

/// <summary>Отметить все уведомления пользователя прочитанными; возвращает количество изменённых.</summary>
public sealed record MarkAllNotificationsReadCommand : ICommand<int>;

/// <summary>Частичное обновление настроек уведомлений (глобальные флаги и матрица тип×канал).</summary>
public sealed record UpdateNotificationPreferencesCommand(bool? PushEnabled, bool? EmailEnabled,
    Dictionary<string, NotificationChannelUpdateDto>? PerType) : ICommand<NotificationPreferencesDto>;

/// <summary>Регистрация Expo push-токена устройства (токен уникален на установку).</summary>
public sealed record RegisterPushDeviceCommand(string? ExpoPushToken, string? Platform)
    : ICommand<PushDeviceDto>;

public sealed record RemovePushDeviceCommand(Guid DeviceId) : ICommand;

public sealed record RemovePushDeviceByTokenCommand(string? ExpoPushToken) : ICommand;

/// <summary>Админская рассылка по списку пользователей или по системной роли.</summary>
public sealed record BroadcastNotificationCommand(IReadOnlyList<Guid>? UserIds, string? Role,
    NotificationType Type, string? Title, string? Message) : ICommand<BroadcastResultDto>;

public sealed class MarkNotificationReadCommandHandler
    : ICommandHandler<MarkNotificationReadCommand, NotificationDto>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public MarkNotificationReadCommandHandler(IAppDbContext db, IClock clock, ICurrentUser currentUser)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
    }

    public async Task<NotificationDto> HandleAsync(MarkNotificationReadCommand command,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var notification = await _db.Notifications
            .FirstOrDefaultAsync(item => item.Id == command.NotificationId && item.UserId == userId,
                cancellationToken)
            ?? throw AppExceptions.NotFound("Уведомление не найдено.");

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = _clock.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
        }

        return NotificationMappings.ToDto(notification);
    }
}

public sealed class MarkAllNotificationsReadCommandHandler : ICommandHandler<MarkAllNotificationsReadCommand, int>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public MarkAllNotificationsReadCommandHandler(IAppDbContext db, IClock clock, ICurrentUser currentUser)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
    }

    public async Task<int> HandleAsync(MarkAllNotificationsReadCommand command,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var now = _clock.UtcNow;
        var pending = await _db.Notifications
            .Where(item => item.UserId == userId && !item.IsRead)
            .ToListAsync(cancellationToken);

        foreach (var notification in pending)
        {
            notification.IsRead = true;
            notification.ReadAt = now;
        }

        if (pending.Count > 0) await _db.SaveChangesAsync(cancellationToken);
        return pending.Count;
    }
}

public sealed class UpdateNotificationPreferencesCommandHandler
    : ICommandHandler<UpdateNotificationPreferencesCommand, NotificationPreferencesDto>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public UpdateNotificationPreferencesCommandHandler(IAppDbContext db, IClock clock,
        ICurrentUser currentUser)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
    }

    public async Task<NotificationPreferencesDto> HandleAsync(UpdateNotificationPreferencesCommand command,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var updates = new Dictionary<NotificationType, ChannelPreference?>();
        foreach (var (rawType, update) in command.PerType ?? new Dictionary<string, NotificationChannelUpdateDto>())
        {
            if (!NotificationPreferenceRules.TryParseType(rawType, out var type))
            {
                throw AppExceptions.Validation($"Неизвестный тип уведомления: «{rawType}».");
            }

            if (update is null) continue;
            updates[type] = new ChannelPreference(update.Push ?? true, update.Email ?? true, update.InApp ?? true);
        }

        var current = await NotificationPreferencesStore.LoadAsync(_db, userId, cancellationToken);
        var merged = await NotificationPreferencesStore.UpdateAsync(_db, userId, current, command.PushEnabled,
            command.EmailEnabled, updates, _clock.UtcNow, userId, cancellationToken);

        return NotificationMappings.ToDto(merged);
    }
}

public sealed class RegisterPushDeviceCommandHandler
    : ICommandHandler<RegisterPushDeviceCommand, PushDeviceDto>
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public RegisterPushDeviceCommandHandler(IAppDbContext db, IClock clock, ICurrentUser currentUser)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
    }

    public async Task<PushDeviceDto> HandleAsync(RegisterPushDeviceCommand command,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var token = (command.ExpoPushToken ?? string.Empty).Trim();
        if (token.Length < 10 || token.Length > 512)
        {
            throw AppExceptions.Validation("expoPushToken обязателен и должен быть корректным Expo-токеном.");
        }

        var platform = NotificationMappings.NormalizePlatform(command.Platform);
        var now = _clock.UtcNow;

        // A token is globally unique per installation: re-registering from another account reassigns it.
        var device = await _db.PushDevices.FirstOrDefaultAsync(item => item.ExpoPushToken == token,
            cancellationToken);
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
        return new PushDeviceDto(device.Id, device.ExpoPushToken, device.Platform, device.RegisteredAt,
            device.LastSeenAt, device.IsActive);
    }
}

public sealed class RemovePushDeviceCommandHandler : ICommandHandler<RemovePushDeviceCommand>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public RemovePushDeviceCommandHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task HandleAsync(RemovePushDeviceCommand command, CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var device = await _db.PushDevices
            .FirstOrDefaultAsync(item => item.Id == command.DeviceId && item.UserId == userId,
                cancellationToken)
            ?? throw AppExceptions.NotFound("Устройство не найдено.");

        _db.PushDevices.Remove(device);
        await _db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class RemovePushDeviceByTokenCommandHandler : ICommandHandler<RemovePushDeviceByTokenCommand>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public RemovePushDeviceByTokenCommandHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task HandleAsync(RemovePushDeviceByTokenCommand command, CancellationToken cancellationToken)
    {
        var token = (command.ExpoPushToken ?? string.Empty).Trim();
        if (token.Length == 0) throw AppExceptions.Validation("Параметр expoPushToken обязателен.");

        var userId = _currentUser.RequireUserId();
        var device = await _db.PushDevices
            .FirstOrDefaultAsync(item => item.ExpoPushToken == token && item.UserId == userId,
                cancellationToken)
            ?? throw AppExceptions.NotFound("Устройство не найдено.");

        _db.PushDevices.Remove(device);
        await _db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class BroadcastNotificationCommandHandler
    : ICommandHandler<BroadcastNotificationCommand, BroadcastResultDto>
{
    private readonly IAppDbContext _db;
    private readonly IAuditLogger _audit;
    private readonly INotificationService _notifications;

    public BroadcastNotificationCommandHandler(IAppDbContext db, IAuditLogger audit,
        INotificationService notifications)
    {
        _db = db;
        _audit = audit;
        _notifications = notifications;
    }

    public async Task<BroadcastResultDto> HandleAsync(BroadcastNotificationCommand command,
        CancellationToken cancellationToken)
    {
        var title = (command.Title ?? string.Empty).Trim();
        var message = (command.Message ?? string.Empty).Trim();
        if (title.Length == 0) throw AppExceptions.Validation("Поле title обязательно.");
        if (message.Length == 0) throw AppExceptions.Validation("Поле message обязательно.");

        List<Guid> recipients;
        if (command.UserIds is { Count: > 0 })
        {
            var requested = command.UserIds.Where(id => id != Guid.Empty).Distinct().ToArray();
            recipients = await _db.Users.AsNoTracking()
                .Where(user => requested.Contains(user.Id))
                .Select(user => user.Id)
                .ToListAsync(cancellationToken);
        }
        else
        {
            var role = (command.Role ?? string.Empty).Trim();
            if (!SystemRoles.All.Contains(role, StringComparer.OrdinalIgnoreCase))
            {
                throw AppExceptions.Validation(
                    "Укажите userIds или role (User, Moderator, Administrator).");
            }

            recipients = await _db.UserRoles.AsNoTracking()
                .Where(link => link.Role.Name == role)
                .Select(link => link.UserId)
                .Distinct()
                .ToListAsync(cancellationToken);
        }

        if (recipients.Count == 0)
        {
            throw AppExceptions.Validation("Не найдено получателей для рассылки.");
        }

        await _notifications.NotifyManyAsync(recipients, command.Type, title, message, null,
            cancellationToken);
        await _audit.LogAsync("notifications.broadcast", "Notification", null,
            JsonSerializer.Serialize(new
            {
                type = command.Type.ToString(),
                role = command.Role,
                count = recipients.Count,
                title
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web)), cancellationToken);

        return new BroadcastResultDto(recipients.Count, recipients.Count);
    }
}
