using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Abstractions;
using GroupGame.Application.Common;
using GroupGame.Application.Features.Notifications;
using GroupGame.Domain.Enums;

namespace GroupGame.Api.Endpoints.Notifications;

/// <summary>
/// Notification inbox, preferences and push-device registration (docs/API.md §Уведомления).
/// Everything is scoped to the authenticated user; ids are always verified against the JWT owner.
/// </summary>
public sealed class NotificationsEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var notifications = app.MapApiGroup("notifications", "Уведомления")
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser);

        notifications.MapGet("", async (int? page, int? pageSize, bool? unreadOnly, NotificationType? type,
                ICurrentUser currentUser, NotificationInboxService service,
                CancellationToken cancellationToken) =>
        {
            var userId = currentUser.RequireUserId();
            var result = await service.GetAsync(userId, PageQuery.Of(page, pageSize), unreadOnly ?? false, type,
                cancellationToken);
            return Results.Ok(result);
        });

        notifications.MapGet("/unread-count", async (ICurrentUser currentUser,
                NotificationInboxService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.GetUnreadCountAsync(currentUser.RequireUserId(), cancellationToken)));

        notifications.MapPost("/{id:guid}/read", async (Guid id, ICurrentUser currentUser,
                NotificationInboxService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.MarkReadAsync(currentUser.RequireUserId(), id, cancellationToken)));

        notifications.MapPost("/read-all", async (ICurrentUser currentUser, NotificationInboxService service,
                CancellationToken cancellationToken) =>
        {
            var updated = await service.MarkAllReadAsync(currentUser.RequireUserId(), cancellationToken);
            return Results.Ok(new { updated });
        });

        notifications.MapGet("/devices", async (ICurrentUser currentUser, NotificationInboxService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.GetDevicesAsync(currentUser.RequireUserId(), cancellationToken)));

        notifications.MapPost("/devices", async (RegisterPushDeviceRequest request, ICurrentUser currentUser,
                NotificationInboxService service, CancellationToken cancellationToken) =>
        {
            var device = await service.RegisterDeviceAsync(currentUser.RequireUserId(), request,
                cancellationToken);
            return Results.Created($"/api/notifications/devices/{device.Id}", device);
        });

        notifications.MapDelete("/devices/{id:guid}", async (Guid id, ICurrentUser currentUser,
                NotificationInboxService service, CancellationToken cancellationToken) =>
        {
            await service.RemoveDeviceAsync(currentUser.RequireUserId(), id, cancellationToken);
            return Results.NoContent();
        });

        notifications.MapDelete("/devices", async (string? expoPushToken, ICurrentUser currentUser,
                NotificationInboxService service, CancellationToken cancellationToken) =>
        {
            await service.RemoveDeviceByTokenAsync(currentUser.RequireUserId(), expoPushToken, cancellationToken);
            return Results.NoContent();
        });

        var preferences = app.MapApiGroup("notification-preferences", "Уведомления")
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser);

        preferences.MapGet("", async (ICurrentUser currentUser, NotificationInboxService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.GetPreferencesAsync(currentUser.RequireUserId(), cancellationToken)));

        preferences.MapPut("", async (UpdateNotificationPreferencesRequest request, ICurrentUser currentUser,
                NotificationInboxService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.UpdatePreferencesAsync(currentUser.RequireUserId(), request,
                cancellationToken)));
    }
}

/// <summary>
/// Admin notification journal and broadcast. Journal is readable by moderators; mass messaging is
/// restricted to administrators because it reaches every user of the platform.
/// </summary>
public sealed class AdminNotificationsEndpoints : IEndpointGroup
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var journal = app.MapApiGroup("admin/notifications", "Админ: уведомления")
            .RequireAuthorization(ServiceRegistration.PolicyRequireModerator);

        journal.MapGet("", async (int? page, int? pageSize, Guid? userId, NotificationType? type,
                bool? isRead, DateTimeOffset? from, DateTimeOffset? to, NotificationInboxService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.GetJournalAsync(PageQuery.Of(page, pageSize), userId, type, isRead, from,
                to, cancellationToken)));

        journal.MapPost("/broadcast", async (BroadcastNotificationRequest request,
                INotificationService notifications, NotificationInboxService service,
                CancellationToken cancellationToken) =>
            Results.Ok(await service.BroadcastAsync(request, notifications, cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);
    }
}
