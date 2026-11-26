using GroupGame.Api.Endpoints;
using GroupGame.Api.Infrastructure;
using GroupGame.Application.Cqrs;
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
                IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetNotificationsQuery,
                GroupGame.Application.Common.PagedResult<NotificationDto>>(
                new GetNotificationsQuery(page, pageSize, unreadOnly ?? false, type), cancellationToken)));

        notifications.MapGet("/unread-count", async (IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetUnreadCountQuery, UnreadCountDto>(
                new GetUnreadCountQuery(), cancellationToken)));

        notifications.MapPost("/{id:guid}/read", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<MarkNotificationReadCommand, NotificationDto>(
                new MarkNotificationReadCommand(id), cancellationToken)));

        notifications.MapPost("/read-all", async (ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            var updated = await dispatcher.SendAsync<MarkAllNotificationsReadCommand, int>(
                new MarkAllNotificationsReadCommand(), cancellationToken);
            return Results.Ok(new { updated });
        });

        notifications.MapGet("/devices", async (IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetPushDevicesQuery, IReadOnlyList<PushDeviceDto>>(
                new GetPushDevicesQuery(), cancellationToken)));

        notifications.MapPost("/devices", async (RegisterPushDeviceCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
        {
            var device = await dispatcher.SendAsync<RegisterPushDeviceCommand, PushDeviceDto>(command,
                cancellationToken);
            return Results.Created($"/api/notifications/devices/{device.Id}", device);
        });

        notifications.MapDelete("/devices/{id:guid}", async (Guid id, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync(new RemovePushDeviceCommand(id), cancellationToken);
            return Results.NoContent();
        });

        notifications.MapDelete("/devices", async (string? expoPushToken, ICommandDispatcher dispatcher,
                CancellationToken cancellationToken) =>
        {
            await dispatcher.SendAsync(new RemovePushDeviceByTokenCommand(expoPushToken), cancellationToken);
            return Results.NoContent();
        });

        var preferences = app.MapApiGroup("notification-preferences", "Уведомления")
            .RequireAuthorization(ServiceRegistration.PolicyRequireUser);

        preferences.MapGet("", async (IQueryDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetNotificationPreferencesQuery, NotificationPreferencesDto>(
                new GetNotificationPreferencesQuery(), cancellationToken)));

        preferences.MapPut("", async (UpdateNotificationPreferencesCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<UpdateNotificationPreferencesCommand,
                NotificationPreferencesDto>(command, cancellationToken)));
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
                bool? isRead, DateTimeOffset? from, DateTimeOffset? to, IQueryDispatcher dispatcher,
                CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.QueryAsync<GetAdminNotificationsQuery,
                GroupGame.Application.Common.PagedResult<AdminNotificationDto>>(
                new GetAdminNotificationsQuery(page, pageSize, userId, type, isRead, from, to),
                cancellationToken)));

        journal.MapPost("/broadcast", async (BroadcastNotificationCommand command,
                ICommandDispatcher dispatcher, CancellationToken cancellationToken) =>
            Results.Ok(await dispatcher.SendAsync<BroadcastNotificationCommand, BroadcastResultDto>(command,
                cancellationToken)))
            .RequireAuthorization(ServiceRegistration.PolicyRequireAdministrator);
    }
}
