using System.Net;
using System.Text.Json;
using GroupGame.Application.Abstractions;
using GroupGame.Domain.Enums;
using GroupGame.Infrastructure.Notifications;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GroupGame.IntegrationTests.Notifications;

/// <summary>
/// Notification inbox, preferences, push devices and the asynchronous dispatcher (ТЗ §16,
/// BUSINESS_RULES R40–R42). Push transport is faked; the outbox state machine is real.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class NotificationsEndpointsTests : ApiTestBase
{
    public NotificationsEndpointsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task InboxAndUnreadCount_ReflectCreatedNotifications()
    {
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);

        await NotifyAsync(player.UserId, NotificationType.JoinConfirmed, "Запись подтверждена", "Вы в игре.",
            new { gameId = Guid.NewGuid() });

        var inbox = await SendAndReadAsync(HttpMethod.Get, "/api/notifications?page=1&pageSize=10", null,
            player.AccessToken);
        var items = inbox.Element("items").EnumerateArray().ToArray();
        Assert.Single(items);
        Assert.Equal("JoinConfirmed", items[0].Text("type"));
        Assert.False(items[0].BoolOr("isRead", true));
        Assert.Equal(JsonValueKind.Object, items[0].Element("data").ValueKind);

        var unread = await SendAndReadAsync(HttpMethod.Get, "/api/notifications/unread-count", null,
            player.AccessToken);
        Assert.Equal(1, unread.IntOr("count", -1));

        var unreadOnly = await SendAndReadAsync(HttpMethod.Get, "/api/notifications?unreadOnly=true", null,
            player.AccessToken);
        Assert.Single(unreadOnly.Element("items").EnumerateArray());
    }

    [Fact]
    public async Task MarkRead_IsIdempotent_AndReadAllClearsInbox()
    {
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);
        await NotifyAsync(player.UserId, NotificationType.GameChanged, "Игра изменена", "Новое время.", null);
        await NotifyAsync(player.UserId, NotificationType.Reminder24h, "Напоминание", "Игра завтра.", null);

        var inbox = await SendAndReadAsync(HttpMethod.Get, "/api/notifications", null, player.AccessToken);
        var first = inbox.Element("items").EnumerateArray().First();

        using var firstRead = await PostAsync($"/api/notifications/{first.GuidId("id")}/read", null,
            player.AccessToken);
        await AssertSuccessAsync(firstRead, HttpStatusCode.OK);
        var readDto = await TestJson.ReadRootAsync(firstRead);
        Assert.True(readDto.BoolOr("isRead", false));

        using var secondRead = await PostAsync($"/api/notifications/{first.GuidId("id")}/read", null,
            player.AccessToken);
        await AssertSuccessAsync(secondRead, HttpStatusCode.OK);

        var count = await SendAndReadAsync(HttpMethod.Get, "/api/notifications/unread-count", null,
            player.AccessToken);
        Assert.Equal(1, count.IntOr("count", -1));

        var readAll = await SendAndReadAsync(HttpMethod.Post, "/api/notifications/read-all", null,
            player.AccessToken);
        Assert.Equal(1, readAll.IntOr("updated", -1));

        var after = await SendAndReadAsync(HttpMethod.Get, "/api/notifications/unread-count", null,
            player.AccessToken);
        Assert.Equal(0, after.IntOr("count", -1));
    }

    [Fact]
    public async Task Inbox_IsIsolatedPerUser_AndRequiresAuthentication()
    {
        var owner = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var stranger = await IssueSessionAsync(TestDataSeeder.Player3Email);
        await NotifyAsync(owner.UserId, NotificationType.NewRating, "Новая оценка", "Вас оценили.", null);

        var strangerInbox = await SendAndReadAsync(HttpMethod.Get, "/api/notifications", null,
            stranger.AccessToken);
        Assert.Empty(strangerInbox.Element("items").EnumerateArray());

        using var anonymous = await GetAsync("/api/notifications");
        await AssertProblemAsync(anonymous, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    [Fact]
    public async Task Preferences_DefaultAllEnabled_AndPutPersistsChannels()
    {
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);

        var defaults = await SendAndReadAsync(HttpMethod.Get, "/api/notification-preferences", null,
            player.AccessToken);
        Assert.True(defaults.BoolOr("pushEnabled", false));
        Assert.True(defaults.BoolOr("emailEnabled", false));
        Assert.Equal(Enum.GetValues<NotificationType>().Length, defaults.Element("perType").EnumerateObject()
            .Count());

        using var put = await PutAsync("/api/notification-preferences", new
        {
            pushEnabled = false,
            perType = new Dictionary<string, object>
            {
                ["GameCancelled"] = new { push = false, email = false, inApp = true }
            }
        }, player.AccessToken);
        await AssertSuccessAsync(put, HttpStatusCode.OK);

        var updated = await TestJson.ReadRootAsync(put);
        Assert.False(updated.BoolOr("pushEnabled", true));
        var cancelled = updated.Element("perType").Element("GameCancelled");
        Assert.False(cancelled.BoolOr("push", true));
        Assert.False(cancelled.BoolOr("email", true));
        Assert.True(cancelled.BoolOr("inApp", false));

        // A disabled type must not be queued for push.
        await NotifyAsync(player.UserId, NotificationType.GameCancelled, "Игра отменена", "Отмена.", null);
        var stored = await Fixture.WithDbAsync(async db => await db.Notifications
            .Where(item => item.UserId == player.UserId && item.Type == NotificationType.GameCancelled)
            .SingleAsync());
        Assert.Null(stored.PushNextAttemptAt);
    }

    [Fact]
    public async Task Preferences_InvalidType_Returns400()
    {
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);

        using var response = await PutAsync("/api/notification-preferences", new
        {
            perType = new Dictionary<string, object> { ["unknownType"] = new { push = false } }
        }, player.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task PushDevices_RegisterListAndRemove()
    {
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);

        using var registered = await PostAsync("/api/notifications/devices", new
        {
            expoPushToken = "ExponentPushToken[qa-device-1]",
            platform = "ios"
        }, player.AccessToken);
        await AssertSuccessAsync(registered, HttpStatusCode.Created);
        var device = await TestJson.ReadRootAsync(registered);
        var deviceId = device.GuidId("id");
        Assert.Equal("ios", device.Text("platform"));

        var list = await SendAndReadAsync(HttpMethod.Get, "/api/notifications/devices", null, player.AccessToken);
        Assert.Contains(list.EnumerateArray(), item => item.GuidId("id") == deviceId);

        using var removed = await DeleteAsync($"/api/notifications/devices/{deviceId}", player.AccessToken);
        await AssertSuccessAsync(removed, HttpStatusCode.NoContent);

        // Token-based removal is supported for clients that do not store the device id.
        using var second = await PostAsync("/api/notifications/devices", new
        {
            expoPushToken = "ExponentPushToken[qa-device-2]",
            platform = "android"
        }, player.AccessToken);
        await AssertSuccessAsync(second, HttpStatusCode.Created);

        using var removedByToken = await DeleteAsync(
            "/api/notifications/devices?expoPushToken=ExponentPushToken%5Bqa-device-2%5D", player.AccessToken);
        await AssertSuccessAsync(removedByToken, HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task PushDevices_InvalidPlatform_Returns400()
    {
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);

        using var response = await PostAsync("/api/notifications/devices", new
        {
            expoPushToken = "ExponentPushToken[qa-device-3]",
            platform = "windows-phone"
        }, player.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task Dispatcher_SendsDueNotificationOnce_AndStopsAfterSuccess()
    {
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);
        await RegisterDeviceAsync(player.UserId, "ExponentPushToken[qa-dispatch-1]");
        await CreateQueuedNotificationAsync(player.UserId, NotificationType.JoinConfirmed, dueMinutesAgo: 1);

        var sender = new RecordingPushSender();
        var sent = await RunDispatcherAsync(sender);
        Assert.Equal(1, sent);
        Assert.Equal(1, sender.Calls.Count);

        var stored = await Fixture.WithDbAsync(async db => await db.Notifications
            .SingleAsync(item => item.UserId == player.UserId));
        Assert.NotNull(stored.PushSentAt);
        Assert.Null(stored.PushNextAttemptAt);
        Assert.Null(stored.PushError);

        // Idempotent: a second pass does not resend the already delivered notification.
        Assert.Equal(0, await RunDispatcherAsync(sender));
        Assert.Single(sender.Calls);
    }

    [Fact]
    public async Task Dispatcher_OnFailure_SchedulesExponentialRetryAndParksAfterMaxAttempts()
    {
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);
        await RegisterDeviceAsync(player.UserId, "ExponentPushToken[qa-dispatch-2]");
        await CreateQueuedNotificationAsync(player.UserId, NotificationType.GameChanged, dueMinutesAgo: 1);

        var sender = new RecordingPushSender { Failure = new HttpRequestException("Expo недоступен") };
        Assert.Equal(0, await RunDispatcherAsync(sender));

        var afterFirst = await Fixture.WithDbAsync(async db => await db.Notifications
            .SingleAsync(item => item.UserId == player.UserId));
        Assert.Equal(1, afterFirst.PushAttempts);
        Assert.NotNull(afterFirst.PushNextAttemptAt);
        Assert.True(afterFirst.PushNextAttemptAt > DateTimeOffset.UtcNow);
        Assert.False(string.IsNullOrWhiteSpace(afterFirst.PushError));

        // Force the next attempt and exhaust the remaining attempts: the row is parked.
        for (var attempt = 2; attempt <= 5; attempt++)
        {
            await Fixture.WithDbAsync(async db =>
            {
                var notification = await db.Notifications.SingleAsync(item => item.UserId == player.UserId);
                notification.PushNextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(-1);
                await db.SaveChangesAsync();
            });
            await RunDispatcherAsync(sender);
        }

        var parked = await Fixture.WithDbAsync(async db => await db.Notifications
            .SingleAsync(item => item.UserId == player.UserId));
        Assert.Equal(5, parked.PushAttempts);
        Assert.Null(parked.PushNextAttemptAt);
        Assert.Null(parked.PushSentAt);
    }

    [Fact]
    public async Task Dispatcher_WithoutActiveDevice_ParksNotification()
    {
        var player = await IssueSessionAsync(TestDataSeeder.Player3Email);
        await CreateQueuedNotificationAsync(player.UserId, NotificationType.Reminder3h, dueMinutesAgo: 1);

        var sent = await RunDispatcherAsync(new RecordingPushSender());

        Assert.Equal(0, sent);
        var stored = await Fixture.WithDbAsync(async db => await db.Notifications
            .SingleAsync(item => item.UserId == player.UserId));
        Assert.Equal("NO_ACTIVE_PUSH_DEVICES", stored.PushError);
        Assert.Null(stored.PushNextAttemptAt);
    }

    [Fact]
    public async Task AdminJournal_AndBroadcast_AreRoleProtected()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        var admin = await IssueSessionAsync(TestDataSeeder.AdminEmail);
        var playerId = await GetUserIdAsync(TestDataSeeder.Player2Email);

        await NotifyAsync(playerId, NotificationType.SubscriptionChanged, "Подписка", "Тариф обновлён.", null);

        var journal = await SendAndReadAsync(
            HttpMethod.Get, $"/api/admin/notifications?userId={playerId}&page=1&pageSize=10", null,
            moderator.AccessToken);
        Assert.Contains(journal.Element("items").EnumerateArray(),
            item => item.Text("type") == "SubscriptionChanged");

        // Moderators cannot broadcast; administrators can.
        using var forbidden = await PostAsync("/api/admin/notifications/broadcast", new
        {
            role = "User",
            type = "ModerationAction",
            title = "Рассылка",
            message = "Текст"
        }, moderator.AccessToken);
        await AssertProblemAsync(forbidden, HttpStatusCode.Forbidden);

        using var broadcast = await PostAsync("/api/admin/notifications/broadcast", new
        {
            userIds = new[] { playerId },
            type = "ModerationAction",
            title = "Важное объявление",
            message = "Текст рассылки"
        }, admin.AccessToken);
        await AssertSuccessAsync(broadcast, HttpStatusCode.OK);
        var result = await TestJson.ReadRootAsync(broadcast);
        Assert.Equal(1, result.IntOr("recipients", -1));

        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var inbox = await GetNotificationsAsync(player.AccessToken);
        Assert.Contains(inbox.Element("items").EnumerateArray(),
            item => item.Text("title") == "Важное объявление");
    }

    [Fact]
    public async Task AdminJournal_RequiresModerator()
    {
        var player = await IssueSessionAsync(TestDataSeeder.PlayerEmail);

        using var response = await GetAsync("/api/admin/notifications", player.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden);
    }

    // ---------------------------------------------------------------- helpers

    private async Task NotifyAsync(Guid userId, NotificationType type, string title, string message,
        object? data)
    {
        await Fixture.WithScopeAsync(async services =>
        {
            var notifications = services.GetRequiredService<INotificationService>();
            await notifications.NotifyAsync(userId, type, title, message, data);
        });
    }

    private async Task RegisterDeviceAsync(Guid userId, string token)
    {
        await Fixture.WithDbAsync(async db =>
        {
            db.PushDevices.Add(new GroupGame.Domain.Entities.PushDevice
            {
                UserId = userId,
                ExpoPushToken = token,
                Platform = "ios",
                RegisteredAt = DateTimeOffset.UtcNow,
                IsActive = true
            });
            await db.SaveChangesAsync();
        });
    }

    private async Task CreateQueuedNotificationAsync(Guid userId, NotificationType type, int dueMinutesAgo)
    {
        await Fixture.WithDbAsync(async db =>
        {
            db.Notifications.Add(new GroupGame.Domain.Entities.Notification
            {
                UserId = userId,
                Type = type,
                Title = "Тестовое уведомление",
                Message = "Текст",
                CreatedAt = DateTimeOffset.UtcNow,
                PushNextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(-dueMinutesAgo)
            });
            await db.SaveChangesAsync();
        });
    }

    private async Task<int> RunDispatcherAsync(IPushSender sender)
    {
        return await Fixture.WithScopeAsync(async services =>
        {
            var db = services.GetRequiredService<IAppDbContext>();
            var clock = services.GetRequiredService<IClock>();
            var options = new NotificationOptions
            {
                MaxPushAttempts = 5,
                BatchSize = 50,
                BackoffMinutes = new[] { 2, 5, 15, 60, 240 }
            };
            return await NotificationDispatchJob.DispatchAsync(db, sender, clock, options);
        });
    }

    private sealed class RecordingPushSender : IPushSender
    {
        public List<(IReadOnlyCollection<string> Tokens, string Title, string Body)> Calls { get; } = new();

        public Exception? Failure { get; init; }

        public Task SendAsync(IReadOnlyCollection<string> pushTokens, string title, string body,
            IReadOnlyDictionary<string, string>? data = null, CancellationToken cancellationToken = default)
        {
            if (Failure is not null) throw Failure;
            Calls.Add((pushTokens, title, body));
            return Task.CompletedTask;
        }
    }
}
