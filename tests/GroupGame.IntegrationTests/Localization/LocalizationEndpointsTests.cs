using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Games;
using GroupGame.IntegrationTests.Harness;
using Xunit;

namespace GroupGame.IntegrationTests.Localization;

/// <summary>
/// Многоязычность на живом API: язык пользователя сохраняется в профиле, уведомления
/// создаются на его языке, а <c>Accept-Language</c> локализует текст ошибок ProblemDetails.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class LocalizationEndpointsTests : GamesTestBase
{
    public LocalizationEndpointsTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task Notifications_UseRecipientLanguage()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(maxPlayers: 4, name: "Localized game");

        // Организатор переключает язык профиля на английский.
        using var update = await PutAsync("/api/users/me", new { preferredLanguage = "en" },
            organizer.AccessToken);
        await AssertSuccessAsync(update, HttpStatusCode.OK);

        using var join = await JoinAsync(gameId, player2.AccessToken);
        await AssertSuccessAsync(join, HttpStatusCode.Created);

        var notifications = await NotificationsAsync(organizer.UserId, NotificationType.ParticipantJoined);
        var notification = Assert.Single(notifications);
        Assert.Equal("New participant", notification.Title);
        Assert.Contains("Localized game", notification.Message);
        Assert.False(string.IsNullOrWhiteSpace(notification.Message));

        // Остальные уведомления организатора тоже на английском.
        var mine = await NotificationsAsync(organizer.UserId, NotificationType.GameFull);
        if (mine.Count > 0)
        {
            Assert.DoesNotContain("Игрок", mine[0].Title);
        }
    }

    [Fact]
    public async Task Notifications_KyrgyzLanguage_TitleLocalized()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var gameId = await CreateGameDirectAsync(maxPlayers: 4, name: "Кыргызча оюн");

        using var update = await PutAsync("/api/users/me", new { preferredLanguage = "ky" },
            organizer.AccessToken);
        await AssertSuccessAsync(update, HttpStatusCode.OK);

        using var join = await JoinAsync(gameId, player2.AccessToken);
        await AssertSuccessAsync(join, HttpStatusCode.Created);

        var notification = Assert.Single(await NotificationsAsync(organizer.UserId,
            NotificationType.ParticipantJoined));
        Assert.Equal("Жаңы катышуучу", notification.Title);
        Assert.Contains("Кыргызча оюн", notification.Message);
    }

    [Theory]
[InlineData("en", "not found")]
[InlineData("ky", "табылган жок")]
    public async Task ApiErrors_AreLocalizedByAcceptLanguage(string language, string expectedFragment)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/games/{Guid.NewGuid()}");
        request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(language));
        using var response = await Client.SendAsync(request);

        var root = await AssertProblemAsync(response, HttpStatusCode.NotFound);
        var detail = root.Text("detail");
        Assert.NotNull(detail);
        Assert.Contains(expectedFragment, detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ApiErrors_DefaultToRussian()
    {
        using var response = await GetAsync($"/api/games/{Guid.NewGuid()}");
        var root = await AssertProblemAsync(response, HttpStatusCode.NotFound);
        Assert.Contains("не найдена", root.Text("detail"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Profile_LanguageIsValidated()
    {
        var player = await PlayerAsync(3);
        using var invalid = await PutAsync("/api/users/me", new { preferredLanguage = "not-a-language" },
            player.AccessToken);
        await AssertProblemAsync(invalid, HttpStatusCode.BadRequest);

        using var valid = await PutAsync("/api/users/me", new { preferredLanguage = "en-US" },
            player.AccessToken);
        var profile = await TestJson.ReadRootAsync(valid);
        Assert.Equal("en-US", profile.Text("preferredLanguage"));
    }
}
