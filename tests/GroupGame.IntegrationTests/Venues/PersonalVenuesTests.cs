using System.Net;
using System.Text.Json;
using GroupGame.Domain.Enums;
using GroupGame.IntegrationTests.Games;
using GroupGame.IntegrationTests.Harness;
using Xunit;

namespace GroupGame.IntegrationTests.Venues;

/// <summary>
/// Личные залы организатора (видны только владельцу) и запрет двойного бронирования зала:
/// пересечение интервалов проверяется сервером при создании и изменении игры (ТЗ §10–§11).
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class PersonalVenuesTests : GamesTestBase
{
    public PersonalVenuesTests(GroupGameApiFactory factory) : base(factory)
    {
    }

    private async Task<Guid> CreateVenueAsync(string accessToken, string? name = null, decimal? rentalCost = null)
    {
        var catalog = await GetCatalogAsync();
        using var response = await PostAsync("/api/venues", new
        {
            cityId = catalog.CityId,
            name = name ?? $"Зал {Guid.NewGuid():N}",
            address = "ул. Тестовая, 1",
            description = "Личный зал организатора",
            rentalCost
        }, accessToken);
        await AssertSuccessAsync(response, HttpStatusCode.Created);
        return (await TestJson.ReadRootAsync(response)).GuidId("id");
    }

    private async Task<JsonElement> GetVenuesAsync(string? accessToken = null) =>
        await SendAndReadAsync(HttpMethod.Get, "/api/venues", null, accessToken);

    private static bool ContainsName(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Array &&
        root.EnumerateArray().Any(item => item.Text("name") == name);

    [Fact]
    public async Task CreateVenue_FreeUser_ReturnsEntitlementRequired()
    {
        // Личные залы доступны только Premium — та же проверка entitlement, что и создание игры.
        var freePlayer = await PlayerAsync(2);
        var catalog = await GetCatalogAsync();

        using var response = await PostAsync("/api/venues", new
        {
            cityId = catalog.CityId,
            name = $"Зал без Premium {Guid.NewGuid():N}",
            address = "ул. Тестовая, 2"
        }, freePlayer.AccessToken);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "ENTITLEMENT_REQUIRED");
    }

    [Fact]
    public async Task PersonalVenue_VisibleOnlyToOwner()
    {
        var organizer = await OrganizerAsync();
        var other = await PlayerAsync(2);
        var name = $"Мой зал {Guid.NewGuid():N}";

        var venueId = await CreateVenueAsync(organizer.AccessToken, name);
        Assert.NotEqual(Guid.Empty, venueId);

        // Владелец видит зал в общем списке и в «моих площадках».
        Assert.True(ContainsName(await GetVenuesAsync(organizer.AccessToken), name));
        var mine = await SendAndReadAsync(HttpMethod.Get, "/api/venues/my", null, organizer.AccessToken);
        Assert.Contains(mine.EnumerateArray(), item => item.Text("name") == name);

        // Другой организатор и анонимный клиент — не видят.
        Assert.False(ContainsName(await GetVenuesAsync(other.AccessToken), name));
        Assert.False(ContainsName(await GetVenuesAsync(), name));
        var otherMine = await SendAndReadAsync(HttpMethod.Get, "/api/venues/my", null, other.AccessToken);
        Assert.DoesNotContain(otherMine.EnumerateArray(), item => item.Text("name") == name);

        // Карточка чужого личного зала недоступна.
        using var foreign = await GetAsync($"/api/venues/{venueId}", other.AccessToken);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PersonalVenue_RentalCost_IsSavedAndVisibleOnlyToOwner()
    {
        var organizer = await OrganizerAsync();
        var other = await PlayerAsync(2);
        var name = $"Зал с арендой {Guid.NewGuid():N}";
        var venueId = await CreateVenueAsync(organizer.AccessToken, name, 1250.50m);

        var mine = await SendAndReadAsync(HttpMethod.Get, "/api/venues/my", null, organizer.AccessToken);
        var venue = mine.EnumerateArray().Single(item => item.GuidId("id") == venueId);
        Assert.Equal(1250.50m, venue.DecimalOr("rentalCost", 0m));

        using var updated = await PutAsync($"/api/venues/{venueId}", new { rentalCost = 1500m }, organizer.AccessToken);
        await AssertSuccessAsync(updated, HttpStatusCode.OK);
        Assert.Equal(1500m, (await TestJson.ReadRootAsync(updated)).DecimalOr("rentalCost", 0m));

        // Другой организатор не видит ни список, ни карточку, ни стоимость аренды.
        var otherList = await GetVenuesAsync(other.AccessToken);
        Assert.False(ContainsName(otherList, name));
        using var foreign = await GetAsync($"/api/venues/{venueId}", other.AccessToken);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CreateGame_OnBusyVenue_ReturnsConflict_AdjacentTimeAllowed()
    {
        var organizer = await OrganizerAsync();
        var venueId = await CreateVenueAsync(organizer.AccessToken);
        var start = DateTimeOffset.UtcNow.AddDays(5);
        start = new DateTimeOffset(start.Year, start.Month, start.Day, 18, 0, 0, TimeSpan.Zero);

        await CreateGameAsync(organizer.AccessToken, name: "Первая игра", startUtc: start, venueId: venueId);

        // Пересечение по времени — 409.
        using var conflict = await PostAsync("/api/games",
            await CreateGameBodyAsync(name: "Пересечение", startUtc: start.AddMinutes(60), venueId: venueId),
            organizer.AccessToken);
        await AssertProblemAsync(conflict, HttpStatusCode.Conflict, ErrorCodesVenueConflict);

        // Соседний интервал (начало ровно в момент окончания предыдущей) — разрешено.
        using var adjacent = await PostAsync("/api/games",
            await CreateGameBodyAsync(name: "Соседняя игра", startUtc: start.AddMinutes(120), venueId: venueId),
            organizer.AccessToken);
        await AssertSuccessAsync(adjacent, HttpStatusCode.Created);
    }

    [Fact]
    public async Task VenueAvailability_ShowsConflict()
    {
        var organizer = await OrganizerAsync();
        var venueId = await CreateVenueAsync(organizer.AccessToken);
        var start = DateTimeOffset.UtcNow.AddDays(6);
        start = new DateTimeOffset(start.Year, start.Month, start.Day, 12, 0, 0, TimeSpan.Zero);
        var game = await CreateGameAsync(organizer.AccessToken, name: "Занятый слот", startUtc: start,
            venueId: venueId);

        var busy = await SendAndReadAsync(HttpMethod.Get,
            $"/api/venues/{venueId}/availability?startUtc={Uri.EscapeDataString(start.AddMinutes(30).ToString("O"))}&durationMinutes=60",
            null, organizer.AccessToken);
        Assert.False(busy.BoolOr("isAvailable", true));
        Assert.Equal(game.Id, busy.Element("conflicts")[0].GuidId("gameId"));

        var free = await SendAndReadAsync(HttpMethod.Get,
            $"/api/venues/{venueId}/availability?startUtc={Uri.EscapeDataString(start.AddMinutes(120).ToString("O"))}&durationMinutes=60",
            null, organizer.AccessToken);
        Assert.True(free.BoolOr("isAvailable", false));
    }

    [Fact]
    public async Task UpdateGame_ToBusyTime_ReturnsConflict()
    {
        var organizer = await OrganizerAsync();
        var venueId = await CreateVenueAsync(organizer.AccessToken);
        var start = DateTimeOffset.UtcNow.AddDays(7);
        start = new DateTimeOffset(start.Year, start.Month, start.Day, 10, 0, 0, TimeSpan.Zero);

        await CreateGameAsync(organizer.AccessToken, name: "Существующая игра", startUtc: start, venueId: venueId);
        var second = await CreateGameAsync(organizer.AccessToken, name: "Переносимая игра",
            startUtc: start.AddHours(4), venueId: venueId);

        using var response = await PutAsync($"/api/games/{second.Id}",
            new { startDateTimeUtc = start.AddMinutes(30) }, organizer.AccessToken);
        await AssertProblemAsync(response, HttpStatusCode.Conflict, ErrorCodesVenueConflict);
    }

    [Fact]
    public async Task UpdateGame_NotifiesAllParticipants()
    {
        var organizer = await OrganizerAsync();
        var player2 = await PlayerAsync(2);
        var player3 = await PlayerAsync(3);
        var venueId = await CreateVenueAsync(organizer.AccessToken);
        var start = DateTimeOffset.UtcNow.AddDays(8);
        start = new DateTimeOffset(start.Year, start.Month, start.Day, 19, 0, 0, TimeSpan.Zero);

        var game = await CreateGameAsync(organizer.AccessToken, name: "Игра с изменениями",
            startUtc: start, venueId: venueId, maxPlayers: 2);
        using var joinMain = await JoinAsync(game.Id, player2.AccessToken);
        await AssertSuccessAsync(joinMain, HttpStatusCode.Created);
        using var joinWaitlist = await JoinAsync(game.Id, player3.AccessToken);
        await AssertSuccessAsync(joinWaitlist, HttpStatusCode.Created);

        using var update = await PutAsync($"/api/games/{game.Id}",
            new { description = "Обновлённое описание", priceAmount = 700m }, organizer.AccessToken);
        await AssertSuccessAsync(update, HttpStatusCode.OK);

        // Уведомление об изменении получают и основной состав, и резерв; в data есть gameId.
        foreach (var participant in new[] { player2, player3 })
        {
            var notifications = await NotificationsAsync(participant.UserId, NotificationType.GameChanged);
            var notification = Assert.Single(notifications);
            Assert.Contains(game.Id.ToString(), notification.DataJson);
        }
    }

    [Fact]
    public async Task ForeignPersonalVenue_CannotBeUsed()
    {
        var organizer = await OrganizerAsync();
        var other = await PlayerAsync(2);
        await GrantPremiumAsync(other.UserId);
        var foreignVenueId = await CreateVenueAsync(other.AccessToken);

        using var response = await PostAsync("/api/games",
            await CreateGameBodyAsync(name: "Чужой зал", venueId: foreignVenueId), organizer.AccessToken);
        await AssertProblemAsync(response, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DeleteVenue_WithFutureGame_ReturnsConflict()
    {
        var organizer = await OrganizerAsync();
        var venueId = await CreateVenueAsync(organizer.AccessToken);
        var game = await CreateGameAsync(organizer.AccessToken, name: "Будущая игра",
            startUtc: DateTimeOffset.UtcNow.AddDays(9), venueId: venueId);

        using var refused = await DeleteAsync($"/api/venues/{venueId}", organizer.AccessToken);
        await AssertProblemAsync(refused, HttpStatusCode.Conflict, ErrorCodesVenueInUse);

        await CancelGameAsync(game.Id, organizer.AccessToken);
        using var deleted = await DeleteAsync($"/api/venues/{venueId}", organizer.AccessToken);
        await AssertSuccessAsync(deleted, HttpStatusCode.NoContent);

        var mine = await SendAndReadAsync(HttpMethod.Get, "/api/venues/my", null, organizer.AccessToken);
        Assert.DoesNotContain(mine.EnumerateArray(), item => item.Text("name") is not null &&
                                                             item.GuidId("id") == venueId);
    }

    private const string ErrorCodesVenueConflict = "VENUE_TIME_CONFLICT";
    private const string ErrorCodesVenueInUse = "VENUE_IN_USE";
}
