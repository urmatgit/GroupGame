using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Cqrs;
using GroupGame.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GroupGame.Application.Features.Notifications;

/// <summary>Входящие уведомления текущего пользователя (пагинация, фильтр непрочитанных и типа).</summary>
public sealed record GetNotificationsQuery(int? Page, int? PageSize, bool UnreadOnly, NotificationType? Type)
    : IQuery<PagedResult<NotificationDto>>;

public sealed record GetUnreadCountQuery : IQuery<UnreadCountDto>;

public sealed record GetNotificationPreferencesQuery : IQuery<NotificationPreferencesDto>;

public sealed record GetPushDevicesQuery : IQuery<IReadOnlyList<PushDeviceDto>>;

/// <summary>Журнал уведомлений для админ-панели (фильтры + пагинация).</summary>
public sealed record GetAdminNotificationsQuery(int? Page, int? PageSize, Guid? UserId,
    NotificationType? Type, bool? IsRead, DateTimeOffset? From, DateTimeOffset? To)
    : IQuery<PagedResult<AdminNotificationDto>>;

public sealed class GetNotificationsQueryHandler
    : IQueryHandler<GetNotificationsQuery, PagedResult<NotificationDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetNotificationsQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<PagedResult<NotificationDto>> HandleAsync(GetNotificationsQuery query,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var page = PageQuery.Of(query.Page, query.PageSize);

        var preferences = await NotificationPreferencesStore.LoadAsync(_db, userId, cancellationToken);
        var hiddenTypes = NotificationPreferenceRules.AllTypes
            .Where(type => !preferences.IsEnabled(type, NotificationChannel.InApp))
            .ToArray();

        var notifications = _db.Notifications.AsNoTracking().Where(item => item.UserId == userId);
        if (hiddenTypes.Length > 0) notifications = notifications.Where(item => !hiddenTypes.Contains(item.Type));
        if (query.UnreadOnly) notifications = notifications.Where(item => !item.IsRead);
        if (query.Type is not null) notifications = notifications.Where(item => item.Type == query.Type);

        var total = await notifications.CountAsync(cancellationToken);
        var items = await notifications
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return PagedResult<NotificationDto>.Create(items.Select(NotificationMappings.ToDto).ToArray(), total,
            page);
    }
}

public sealed class GetUnreadCountQueryHandler : IQueryHandler<GetUnreadCountQuery, UnreadCountDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetUnreadCountQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<UnreadCountDto> HandleAsync(GetUnreadCountQuery query,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        var preferences = await NotificationPreferencesStore.LoadAsync(_db, userId, cancellationToken);
        var hiddenTypes = NotificationPreferenceRules.AllTypes
            .Where(type => !preferences.IsEnabled(type, NotificationChannel.InApp))
            .ToArray();

        var notifications = _db.Notifications.AsNoTracking()
            .Where(item => item.UserId == userId && !item.IsRead);
        if (hiddenTypes.Length > 0) notifications = notifications.Where(item => !hiddenTypes.Contains(item.Type));

        return new UnreadCountDto(await notifications.CountAsync(cancellationToken));
    }
}

public sealed class GetNotificationPreferencesQueryHandler
    : IQueryHandler<GetNotificationPreferencesQuery, NotificationPreferencesDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetNotificationPreferencesQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<NotificationPreferencesDto> HandleAsync(GetNotificationPreferencesQuery query,
        CancellationToken cancellationToken)
    {
        var preferences = await NotificationPreferencesStore.LoadAsync(_db, _currentUser.RequireUserId(),
            cancellationToken);
        return NotificationMappings.ToDto(preferences);
    }
}

public sealed class GetPushDevicesQueryHandler
    : IQueryHandler<GetPushDevicesQuery, IReadOnlyList<PushDeviceDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public GetPushDevicesQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<PushDeviceDto>> HandleAsync(GetPushDevicesQuery query,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.RequireUserId();
        return await _db.PushDevices.AsNoTracking()
            .Where(device => device.UserId == userId)
            .OrderByDescending(device => device.LastSeenAt ?? device.RegisteredAt)
            .Select(device => new PushDeviceDto(device.Id, device.ExpoPushToken, device.Platform,
                device.RegisteredAt, device.LastSeenAt, device.IsActive))
            .ToListAsync(cancellationToken);
    }
}

public sealed class GetAdminNotificationsQueryHandler
    : IQueryHandler<GetAdminNotificationsQuery, PagedResult<AdminNotificationDto>>
{
    private readonly IAppDbContext _db;

    public GetAdminNotificationsQueryHandler(IAppDbContext db) => _db = db;

    public async Task<PagedResult<AdminNotificationDto>> HandleAsync(GetAdminNotificationsQuery query,
        CancellationToken cancellationToken)
    {
        var page = PageQuery.Of(query.Page, query.PageSize);
        var notifications = _db.Notifications.AsNoTracking();
        if (query.UserId is { } userId) notifications = notifications.Where(item => item.UserId == userId);
        if (query.Type is not null) notifications = notifications.Where(item => item.Type == query.Type);
        if (query.IsRead is { } isRead) notifications = notifications.Where(item => item.IsRead == isRead);
        if (query.From is { } from) notifications = notifications.Where(item => item.CreatedAt >= from);
        if (query.To is { } to) notifications = notifications.Where(item => item.CreatedAt <= to);

        var total = await notifications.CountAsync(cancellationToken);
        var items = await notifications
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(item => new AdminNotificationDto(item.Id, item.UserId,
                item.User.FirstName + " " + item.User.LastName, item.User.Email, item.Type, item.Title,
                item.Message, item.IsRead, item.CreatedAt, item.ReadAt, item.PushAttempts, item.PushSentAt,
                item.PushNextAttemptAt, item.PushError))
            .ToListAsync(cancellationToken);

        return PagedResult<AdminNotificationDto>.Create(items, total, page);
    }
}
