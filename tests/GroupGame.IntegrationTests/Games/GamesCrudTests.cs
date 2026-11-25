using System.Net;
using System.Text.Json;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GroupGame.IntegrationTests.Games;

/// <summary>Game CRUD acceptance scenarios (ТЗ §7, §21): JWT organizer, entitlement, history and notifications.</summary>
[Collection(TestDatabase.Collection)]
public sealed class GamesCrudTests : GamesTestBase
{
    public GamesCrudTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    private static object GameBody(DemoCatalog catalog, string name, DateTimeOffset? start = null,
        int maxPlayers = 8) => new
    {
        sportId = catalog.SportId,
        name,
        levelId = catalog.LevelId,
        venueId = catalog.VenueId,
        startDateTimeUtc = start ?? DateTimeOffset.UtcNow.AddDays(5),
        durationMinutes = 120,
        timeZoneId = "Europe/Moscow",
        maxPlayers,
        priceAmount = 400m,
        currency = "RUB",
        description = "Создано интеграционным тестом",
        rules = "Стандартные правила",
        visibility = "Public",
        cancellationDeadlineHours = 3
    };

    [Fact]
    public async Task CreateGame_WithoutEntitlement_Returns403()
    {
        var catalog = await GetCatalogAsync();
        var user = await CreateUserDirectAsync("no-entitlement");

        using var response = await PostAsync("/api/games", GameBody(catalog, "Игра без прав"), user.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "ENTITLEMENT_REQUIRED");
    }

    [Fact]
    public async Task CreateGame_WithPremium_TakesOrganizerFromJwt_AndWritesHistory()
    {
        var organizer = await OrganizerAsync();
        var game = await CreateGameAsync(organizer.AccessToken, name: $"QA-создание {Guid.NewGuid():N}");

        Assert.Equal(organizer.UserId, game.Raw.Element("organizer").GuidId("id"));
        Assert.Equal("open", game.Status, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(0, game.OccupiedPlaces);

        using var historyResponse = await GetAsync($"/api/games/{game.Id}/history", organizer.AccessToken);
        await AssertSuccessAsync(historyResponse, HttpStatusCode.OK);
        var history = await TestJson.ReadRootAsync(historyResponse);
        Assert.Equal(JsonValueKind.Array, history.ValueKind);
        Assert.Contains(history.EnumerateArray(),
            item => string.Equals(item.Text("changeType"), "created", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task CreateGame_ValidatesInput()
    {
        var catalog = await GetCatalogAsync();
        var organizer = await OrganizerAsync();

        using (var past = await PostAsync("/api/games",
                   GameBody(catalog, "Прошлая игра", DateTimeOffset.UtcNow.AddDays(-1)), organizer.AccessToken))
        {
            await AssertProblemAsync(past, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        }

        using (var tooFewPlayers = await PostAsync("/api/games",
                   GameBody(catalog, "Один игрок", maxPlayers: 1), organizer.AccessToken))
        {
            await AssertProblemAsync(tooFewPlayers, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        }

        using (var unknownSport = await PostAsync("/api/games", new
                   {
                       sportId = Guid.NewGuid(),
                       name = "Неизвестный спорт",
                       startDateTimeUtc = DateTimeOffset.UtcNow.AddDays(5),
                       durationMinutes = 120,
                       timeZoneId = "Europe/Moscow",
                       maxPlayers = 8,
                       priceAmount = 0m,
                       currency = "RUB",
                       visibility = "Public"
                   }, organizer.AccessToken))
        {
            await AssertProblemAsync(unknownSport, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        }
    }

    [Fact]
    public async Task UpdateGame_SubstantialChanges_AreRecordedAndNotified()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        using var response = await PutAsync($"/api/games/{gameId}", new
        {
            priceAmount = 750m,
            name = "Обновлённое название",
            startDateTimeUtc = DateTimeOffset.UtcNow.AddDays(3)
        }, organizer.AccessToken);
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var updated = await TestJson.ReadRootAsync(response);
        Assert.Equal(750m, updated.RawDecimal("priceAmount"));

        using var historyResponse = await GetAsync($"/api/games/{gameId}/history", organizer.AccessToken);
        await AssertSuccessAsync(historyResponse, HttpStatusCode.OK);
        var history = await TestJson.ReadRootAsync(historyResponse);
        var changeTypes = history.EnumerateArray()
            .Select(item => item.Text("changeType") ?? string.Empty)
            .ToList();
        Assert.Contains(changeTypes, type => string.Equals(type, "timeChanged", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(changeTypes, type => string.Equals(type, "priceChanged", StringComparison.OrdinalIgnoreCase));

        var notifications = await NotificationsAsync(player2.UserId, NotificationType.GameChanged);
        Assert.NotEmpty(notifications);

        var game = await GameRowAsync(gameId);
        Assert.Equal("Обновлённое название", game.Name);
        Assert.Equal(750m, game.PriceAmount);
    }

    [Fact]
    public async Task UpdateGame_ByNonOrganizer_Returns403()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        using var response = await PutAsync($"/api/games/{gameId}", new { priceAmount = 10m },
            player2.AccessToken);
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task CancelGame_NotifiesParticipants_AndClosesRecruitment()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        using var response = await CancelGameAsync(gameId, organizer.AccessToken, "Не собрались");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var body = await TestJson.ReadRootAsync(response);
        Assert.Equal("Cancelled", body.Text("status"), StringComparer.OrdinalIgnoreCase);

        var game = await GameRowAsync(gameId);
        Assert.Equal(GameStatus.Cancelled, game.Status);
        Assert.Equal("Не собрались", game.CancelReason);
        Assert.NotNull(game.CancelledAt);

        var notifications = await NotificationsAsync(player2.UserId, NotificationType.GameCancelled);
        Assert.Single(notifications);

        using var join = await JoinAsync(gameId, player2.AccessToken);
        await AssertProblemAsync(join, HttpStatusCode.UnprocessableEntity, "GAME_NOT_JOINABLE");
    }

    [Fact]
    public async Task CancelGame_CompletedGame_Returns422()
    {
        var organizer = await OrganizerAsync();
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoCompletedGameName);

        using var response = await CancelGameAsync(gameId, organizer.AccessToken, "Поздно");
        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "VALIDATION_ERROR");
    }

    [Fact]
    public async Task CancelGame_ByNonOrganizer_Returns403()
    {
        var player2 = await PlayerAsync(2);
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        using var response = await CancelGameAsync(gameId, player2.AccessToken, "Хочу отменить");
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task GetParticipants_ReturnsMainAndWaitlistSplit()
    {
        var gameId = await GetDemoGameIdAsync(TestDataSeeder.DemoOpenGameName);

        var participants = await GetParticipantsAsync(gameId);

        Assert.Single(participants.Main);
        Assert.Empty(participants.Waitlist);
    }
}
