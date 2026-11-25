using System.Net;
using System.Text.Json;
using GroupGame.IntegrationTests.Harness;
using Xunit;

namespace GroupGame.IntegrationTests.Smoke;

/// <summary>Acceptance scenario §16: in-app notifications are created for participation events.</summary>
[Collection(TestDatabase.Collection)]
public sealed class NotificationsSmokeTests : ApiTestBase
{
    public NotificationsSmokeTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    private static JsonElement[] Items(JsonElement page) =>
        page.Element("items").ValueKind == JsonValueKind.Array
            ? page.Element("items").EnumerateArray().ToArray()
            : Array.Empty<JsonElement>();

    [Fact]
    public async Task JoinGame_CreatesInAppNotificationForParticipant()
    {
        var organizer = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var game = await CreateGameAsync(organizer.AccessToken, maxPlayers: 4);

        using (var join = await JoinAsync(game.Id, player.AccessToken))
        {
            await AssertSuccessAsync(join, HttpStatusCode.Created);
        }

        var notifications = await GetNotificationsAsync(player.AccessToken);

        var items = Items(notifications);
        Assert.NotEmpty(items);
        Assert.Contains(items, item =>
            item.Text("type")?.Contains("join", StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public async Task UnreadCount_AndMarkAsRead_Work()
    {
        var organizer = await IssueSessionAsync(TestDataSeeder.PlayerEmail);
        var player = await IssueSessionAsync(TestDataSeeder.Player2Email);
        var game = await CreateGameAsync(organizer.AccessToken, maxPlayers: 4);

        using (var join = await JoinAsync(game.Id, player.AccessToken))
        {
            await AssertSuccessAsync(join, HttpStatusCode.Created);
        }

        var unreadBefore = await GetUnreadNotificationCountAsync(player.AccessToken);
        Assert.True(unreadBefore >= 1, $"После записи на игру ожидалось непрочитанное уведомление, получено {unreadBefore}.");

        var unreadPage = await GetNotificationsAsync(player.AccessToken, unreadOnly: true);
        var firstUnread = Items(unreadPage).FirstOrDefault();
        Assert.NotEqual(JsonValueKind.Undefined, firstUnread.ValueKind);
        Assert.NotEqual(Guid.Empty, firstUnread.GuidId("id"));

        using var markRead = await PostAsync($"/api/notifications/{firstUnread.GuidId("id")}/read", null,
            player.AccessToken);
        await AssertSuccessAsync(markRead, HttpStatusCode.OK, HttpStatusCode.NoContent);

        var unreadAfter = await GetUnreadNotificationCountAsync(player.AccessToken);
        Assert.True(unreadAfter < unreadBefore, $"Непрочитанных не стало меньше: было {unreadBefore}, стало {unreadAfter}.");
    }

    [Fact]
    public async Task Notifications_WithoutToken_Returns401()
    {
        using var response = await GetAsync("/api/notifications");

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }
}
